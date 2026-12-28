using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D.Lisp
{
    /// <summary>
    /// <c>entget</c>, <c>entmod</c>, <c>entmake</c>, <c>entdel</c>, <c>entnext</c>, <c>entlast</c>, <c>entupd</c> and
    /// <c>handent</c>: the entities of the drawing as lists of groups. An entity is named by its handle. A change made outside
    /// any command opens the undo step of the evaluation first (<see cref="CadCommandSession.OpenLispStep"/>) and is made through
    /// <see cref="CadDocument.ApplyEdit"/>, so that it is undone as any command's change is.
    /// </summary>
    internal static partial class LispDrawing
    {
        /// <summary>What the functions of one interpreter keep between calls: the objects <c>entdel</c> took out, so that a second <c>entdel</c> brings them back, and the names they came back by.</summary>
        internal sealed class DrawingState
        {
            private readonly Dictionary<string, string> _renamed = new Dictionary<string, string>(
                StringComparer.OrdinalIgnoreCase
            );
            private readonly Dictionary<string, List<string>> _renamedFrom = new Dictionary<string, List<string>>(
                StringComparer.OrdinalIgnoreCase
            );

            /// <summary>The handles of the references of each block, by its name, as of <see cref="ReferencesAt"/>.</summary>
            internal Dictionary<string, List<string>> References { get; set; }

            /// <summary>The edit count of the drawing's file when <see cref="References"/> was made.</summary>
            internal int ReferencesAt { get; set; }

            /// <summary>Maps localized <c>initget</c> keywords to their global counterparts (separated by <c>_</c>) for the next input wait.</summary>
            internal Dictionary<string, string> KeywordMap { get; set; }

            /// <summary>The objects <c>entdel</c> erased, by their handle: what is needed to put one back, and the space it stood in.</summary>
            internal Dictionary<string, KeyValuePair<CadClipboardData, string>> Erased { get; } =
                new Dictionary<string, KeyValuePair<CadClipboardData, string>>(StringComparer.OrdinalIgnoreCase);

            /// <summary>Where each entity <c>entdel</c> erased stood in the walk of <c>entnext</c>, by the handle it had.</summary>
            internal Dictionary<string, ErasedPlace> Gone { get; } =
                new Dictionary<string, ErasedPlace>(StringComparer.OrdinalIgnoreCase);

            /// <summary>The place each entity a second <c>entdel</c> brought back had before, by its new handle.</summary>
            internal Dictionary<string, ErasedPlace> BroughtBack { get; } =
                new Dictionary<string, ErasedPlace>(StringComparer.OrdinalIgnoreCase);

            /// <summary>The record each handle of <see cref="BroughtBack"/> was given to, of the reading it was brought back in.</summary>
            internal Dictionary<string, DxfItem> BroughtBackAs { get; } =
                new Dictionary<string, DxfItem>(StringComparer.OrdinalIgnoreCase);

            /// <summary>What getpropertyvalue reads of an erased object written to, as U or REDO left it.</summary>
            internal Dictionary<string, DxfEntity> ErasedAs { get; } =
                new Dictionary<string, DxfEntity>(StringComparer.OrdinalIgnoreCase);

            /// <summary>The extension dictionary (its handle) of each object <c>entdel</c> erased, by the handle the object had: it stays in the drawing, readable, and a second <c>entdel</c> gives it to the entity brought back.</summary>
            internal Dictionary<string, string> Extensions { get; } =
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            /// <summary>The annotation (its handle) of each LEADER <c>entdel</c> erased, by the leader's handle: the leader brought back points at it again.</summary>
            public readonly Dictionary<string, string> Notes = new Dictionary<string, string>(
                StringComparer.OrdinalIgnoreCase
            );

            /// <summary>
            /// Takes over, as what is kept of an erased object, what entdel kept when it erased again the copy it had brought
            /// back for a while, and forgets the copy's handle.
            /// </summary>
            internal void TakeBackCopy(string handle, string made)
            {
                if (Erased.TryGetValue(made, out KeyValuePair<CadClipboardData, string> kept))
                {
                    Erased[handle] = kept;
                }

                if (Extensions.TryGetValue(made, out string extension))
                {
                    Extensions[handle] = extension;
                }

                if (Notes.TryGetValue(made, out string note))
                {
                    Notes[handle] = note;
                }

                _renamed.Remove(handle);
                _renamedFrom.Remove(made);
                BroughtBack.Remove(made);
                BroughtBackAs.Remove(made);
                Gone.Remove(made);
                Erased.Remove(made);
                Extensions.Remove(made);
                Notes.Remove(made);
            }

            /// <summary>The handle an object has now: an entity brought back by <c>entdel</c> has a new one, and the name it had still reaches it.</summary>
            internal string Resolve(string handle, CadDocument document = null)
            {
                if (string.IsNullOrEmpty(handle))
                {
                    return handle;
                }

                // If UNDO restored the original handle live in the drawing, drop the stale rename so a later erase cannot jump to a reused handle.
                if (document != null && document.FindEntity(handle) != null)
                {
                    _renamed.Remove(handle);
                    return handle;
                }

                HashSet<string> seen = null;

                while (_renamed.TryGetValue(handle, out string now))
                {
                    if (seen == null)
                    {
                        seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    }

                    if (!seen.Add(handle))
                    {
                        break;
                    }

                    handle = now;

                    if (document != null && document.FindEntity(handle) != null)
                    {
                        _renamed.Remove(handle);
                        return handle;
                    }
                }

                return handle;
            }

            /// <summary>Gets whether any <c>entdel</c> restore has renamed an entity handle.</summary>
            internal bool HasRenames => _renamed.Count > 0;

            /// <summary>Notes that the object that had a handle has another now.</summary>
            internal void Rename(string was, string now)
            {
                if (
                    _renamed.TryGetValue(was, out string previous)
                    && !string.Equals(previous, now, StringComparison.OrdinalIgnoreCase)
                    && _renamedFrom.TryGetValue(previous, out List<string> oldSources)
                )
                {
                    oldSources.RemoveAll(h => string.Equals(h, was, StringComparison.OrdinalIgnoreCase));
                }

                _renamed[was] = now;

                if (!_renamedFrom.TryGetValue(now, out List<string> sources))
                {
                    sources = new List<string>(1);
                    _renamedFrom[now] = sources;
                }

                if (!sources.Exists(h => string.Equals(h, was, StringComparison.OrdinalIgnoreCase)))
                {
                    sources.Add(was);
                }
            }

            /// <summary>
            /// Finds a prior alias of <paramref name="resolved"/> held in <paramref name="set"/> by walking the reverse
            /// rename map in O(chain length) rather than scanning every handle in <paramref name="set"/>.
            /// </summary>
            internal string FindAliasIn(LispSelectionSet set, string resolved, CadDocument document)
            {
                if (string.IsNullOrEmpty(resolved) || !_renamedFrom.TryGetValue(resolved, out List<string> direct))
                {
                    return null;
                }

                var pending = new Queue<string>();
                var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { resolved };

                for (int i = 0; i < direct.Count; i++)
                {
                    if (visited.Add(direct[i]))
                    {
                        pending.Enqueue(direct[i]);
                    }
                }

                while (pending.Count > 0)
                {
                    string alias = pending.Dequeue();

                    if (
                        set.Contains(alias)
                        && string.Equals(Resolve(alias, document), resolved, StringComparison.OrdinalIgnoreCase)
                    )
                    {
                        return alias;
                    }

                    if (_renamedFrom.TryGetValue(alias, out List<string> earlier))
                    {
                        for (int i = 0; i < earlier.Count; i++)
                        {
                            if (visited.Add(earlier[i]))
                            {
                                pending.Enqueue(earlier[i]);
                            }
                        }
                    }
                }

                return null;
            }
        }

        private static readonly ConditionalWeakTable<LispInterpreter, DrawingState> States =
            new ConditionalWeakTable<LispInterpreter, DrawingState>();

        /// <summary>What the functions of an interpreter keep between calls.</summary>
        internal static DrawingState StateOf(LispInterpreter lisp) => States.GetValue(lisp, _ => new DrawingState());

        static partial void RegisterEntities(LispInterpreter lisp, CadCommandSession session)
        {
            DrawingState state = StateOf(lisp);

            lisp.Define("ENTGET", 1, 2, a => EntGet(lisp, session, state, a));
            lisp.Define("ENTMOD", 1, 1, a => lisp.OnOwner(() => EntMod(lisp, session, state, a[0])));
            lisp.Define("ENTMAKE", 0, 1, a =>
                lisp.OnOwner(() => a.Length == 0 || a[0] == null ? null : EntMake(lisp, session, a[0]))
            );
            lisp.Define("ENTMAKEX", 0, 1, a =>
                lisp.OnOwner(() => a.Length == 0 ? null : EntMakeX(lisp, session, a[0]))
            );
            lisp.Define("ENTDEL", 1, 1, a => EntDel(lisp, session, state, a[0]));
            RegisterMenuFunctions(lisp, session);
            lisp.Define("ENTNEXT", 0, 1, a => EntNext(lisp, session, state, a));
            lisp.Define("ENTLAST", 0, 0, a => lisp.OnOwner(() => EntLast(session, state)));
            lisp.Define("ENTUPD", 1, 1, a => EntUpd(lisp, session, state, a[0]));
            lisp.Define("HANDENT", 1, 1, a => HandEnt(lisp, session, state, LispInterpreter.Str(a[0])));
        }

        /// <summary>The name an argument has to be: <c>bad argument type: lentityp nil</c> for anything else.</summary>
        internal static LispEntityName NameOf(object value) =>
            value as LispEntityName ?? throw LispInterpreter.TypeError("lentityp", value);

        #region Finding

        private sealed class NonSpaceHandleIndex
        {
            internal int EditCount { get; set; }

            internal Dictionary<string, DxfItem> Map { get; set; }
        }

        private static readonly ConditionalWeakTable<DxfFile, NonSpaceHandleIndex> NonSpaceIndexes =
            new ConditionalWeakTable<DxfFile, NonSpaceHandleIndex>();

        private static NonSpaceHandleIndex NonSpaceIndexOf(CadDocument document)
        {
            DxfDatabase database = document.Database;
            DxfFile file = database.File;
            int editCount = file.EditCount;

            if (NonSpaceIndexes.TryGetValue(file, out NonSpaceHandleIndex cached) && cached.EditCount == editCount)
            {
                return cached;
            }

            var map = new Dictionary<string, DxfItem>(StringComparer.OrdinalIgnoreCase);

            void AddIfAbsent(DxfItem record)
            {
                if (
                    record != null
                    && !record.IsRemoved
                    && !string.IsNullOrEmpty(record.Handle)
                    && !map.ContainsKey(record.Handle)
                )
                {
                    map.Add(record.Handle, record);
                }
            }

            foreach (string[] names in TableNames)
            {
                foreach (DxfItem record in file.TableItems(names[1]))
                {
                    AddIfAbsent(record);
                }
            }

            // The symbol tables themselves, which the records name by their 330: the TABLE records of the TABLES section.
            foreach (DxfItem table in file.TableItems("TABLE"))
            {
                AddIfAbsent(table);
            }

            var spaceBlocks = new HashSet<DxfBlockTableRecord>();

            foreach (CadSpace space in document.Spaces)
            {
                spaceBlocks.Add(space.Block);
            }

            if (document.CurrentSpace != null)
            {
                spaceBlocks.Add(document.CurrentSpace.Block);
            }

            foreach (DxfBlockTableRecord block in database.BlockTable)
            {
                DxfSpace entitySpace = block.EntitySpace;

                if (entitySpace == null)
                {
                    continue;
                }

                if (spaceBlocks.Contains(block))
                {
                    // Top-level space entities are already found in O(1) by document.FindEntity; only index their followers.
                    for (int i = 0; i < entitySpace.Count; i++)
                    {
                        DxfItem item = entitySpace[i];

                        if (item.IsRemoved)
                        {
                            continue;
                        }

                        int count = file.RecordCount(item);

                        for (int r = 1; r < count; r++)
                        {
                            AddIfAbsent(file.FollowerOf(item, r));
                        }
                    }
                }
                else
                {
                    IReadOnlyList<DxfItem> walked = block.WalkedItems(out _, out _, out _);

                    for (int i = 0; i < walked.Count; i++)
                    {
                        DxfItem item = walked[i];

                        if (item.IsRemoved)
                        {
                            continue;
                        }

                        AddIfAbsent(item);
                        int count = file.RecordCount(item);

                        for (int r = 1; r < count; r++)
                        {
                            AddIfAbsent(file.FollowerOf(item, r));
                        }
                    }
                }
            }

            // The BLOCK that opens a block definition: the entity (tblobjname "BLOCK" name) names; and the ENDBLK that closes it,
            // which an empty block's BLOCK names as its first entity (-2).
            foreach (DxfFileBlock opening in file.Blocks.Values)
            {
                AddIfAbsent(opening.Head);
                AddIfAbsent(opening.Tail);
            }

            var made = new NonSpaceHandleIndex { EditCount = editCount, Map = map };
            NonSpaceIndexes.Remove(file);
            NonSpaceIndexes.Add(file, made);
            return made;
        }

        /// <summary>
        /// The record of the object a handle names: an entity of a space, one of a block or a record that follows an entity (a
        /// vertex), a symbol table or a record of one, or an object of the OBJECTS section (a dictionary, an XRECORD); null for none or one
        /// erased. Owner thread only.
        /// </summary>
        internal static DxfItem FindItem(CadDocument document, string handle)
        {
            if (string.IsNullOrEmpty(handle))
            {
                return null;
            }

            DxfEntity entity = document.FindEntity(handle);

            if (entity != null)
            {
                return entity.Item;
            }

            DxfFile file = document.Database.File;

            // An object of the OBJECTS section: a dictionary, an XRECORD, what entget lists as AutoCAD lists them.
            if (file.HoldsObjects)
            {
                DxfItem obj = file.ObjectItem(handle);

                if (obj != null)
                {
                    return obj;
                }
            }

            // The index made at an earlier edit still names the record: a write changes what a record holds, not which record a
            // handle is of, so that a loop of entmod over 50 attributes does not make the index of 200 000 block items 50 times.
            // A record erased since, or one given another handle, is not a hit; and a handle it does not know (a record made since)
            // is looked for in an index made again.
            if (
                NonSpaceIndexes.TryGetValue(file, out NonSpaceHandleIndex kept)
                && kept.Map.TryGetValue(handle, out DxfItem keptItem)
                && !keptItem.IsRemoved
                && SameHandle(keptItem.Handle, handle)
            )
            {
                return keptItem;
            }

            return
                NonSpaceIndexOf(document).Map.TryGetValue(handle, out DxfItem found)
                && !found.IsRemoved
                && SameHandle(found.Handle, handle)
                ? found
                : null;
        }

        private static bool SameHandle(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        /// <summary>Where the entities of a block are: its records in order, and for each handle (of an entity or a record that follows one) the entity's place and which of its records it is.</summary>
        internal sealed class BlockIndex
        {
            internal DxfSpace Space { get; set; }

            internal int Version { get; set; }

            internal IReadOnlyList<DxfItem> Items { get; set; }

            internal int Count { get; set; }

            internal bool HasColumns { get; set; }

            internal DxfFile File { get; set; }

            internal int FileEditCount { get; set; }

            internal Dictionary<string, KeyValuePair<int, int>> Map { get; set; }

            /// <summary>The records of the entities that are in the block (not erased, with a handle), in order: made once for the index, so a loop over <c>Item</c> reads each by its place.</summary>
            internal List<DxfItem> Live
            {
                get
                {
                    if (_live == null)
                    {
                        _live = new List<DxfItem>(Items.Count);

                        foreach (DxfItem item in Items)
                        {
                            if (!item.IsRemoved && !string.IsNullOrEmpty(item.Handle))
                            {
                                _live.Add(item);
                            }
                        }
                    }

                    return _live;
                }
            }

            internal int FirstLoadedIndex { get; set; } = -1;

            internal int LastLoadedIndex { get; set; } = -1;

            internal int FirstAddedIndex { get; set; } = -1;

            /// <summary>An entry in <see cref="AddedByHandle"/>: parsed hex handle, index in <see cref="Items"/> (tie-break), and record.</summary>
            internal readonly struct HandleEntry
            {
                internal HandleEntry(ulong handle, int index, DxfItem item)
                {
                    Handle = handle;
                    Index = index;
                    Item = item;
                }

                internal ulong Handle { get; }

                internal int Index { get; }

                internal DxfItem Item { get; }
            }

            private static readonly List<HandleEntry> EmptyAdded = new List<HandleEntry>(0);

            /// <summary>
            /// The live session-added records (<see cref="DxfItem.First"/> &lt; 0) ordered by ascending
            /// <c>(Handle, ItemsIndex)</c>, computed once per index version for O(log n) cross-space <c>entnext</c>
            /// lookup that strictly advances even when handles are out of order.
            /// </summary>
            internal List<HandleEntry> AddedByHandle
            {
                get
                {
                    if (_addedByHandle == null)
                    {
                        if (FirstAddedIndex < 0)
                        {
                            _addedByHandle = EmptyAdded;
                            return _addedByHandle;
                        }

                        _addedByHandle = new List<HandleEntry>(Items.Count - FirstAddedIndex);
                        bool sorted = true;
                        ulong previous = 0;

                        for (int i = FirstAddedIndex; i < Items.Count; i++)
                        {
                            DxfItem item = Items[i];

                            if (item.First >= 0 || !IsLive(item))
                            {
                                continue;
                            }

                            ulong handle = HandleNumber(item.Handle);

                            if (_addedByHandle.Count > 0 && handle < previous)
                            {
                                sorted = false;
                            }

                            previous = handle;
                            _addedByHandle.Add(new HandleEntry(handle, i, item));
                        }

                        if (!sorted)
                        {
                            _addedByHandle.Sort(
                                (a, b) =>
                                {
                                    int byHandle = a.Handle.CompareTo(b.Handle);
                                    return byHandle != 0 ? byHandle : a.Index.CompareTo(b.Index);
                                }
                            );
                        }
                    }

                    return _addedByHandle;
                }
            }

            private List<DxfItem> _live;
            private List<HandleEntry> _addedByHandle;
        }

        private static readonly ConditionalWeakTable<DxfBlockTableRecord, BlockIndex> Indexes =
            new ConditionalWeakTable<DxfBlockTableRecord, BlockIndex>();

        /// <summary>
        /// The index of a block, made again where entities were added to it or taken out since: a walk of the entities of a
        /// block of 20 000, one <c>entnext</c> after another, would search the block from its start each time otherwise.
        /// </summary>
        internal static BlockIndex IndexOf(DxfBlockTableRecord block)
        {
            // The walk of a block looks through it for the columns of an MTEXT: the list of its entities, and its version, are asked first.
            DxfSpace now = block.EntitySpace;

            if (
                now != null
                && Indexes.TryGetValue(block, out BlockIndex current)
                && ReferenceEquals(current.Space, now)
                && current.Version == now.Version
                && current.Count == now.Count
                && (!current.HasColumns || (current.File != null && current.FileEditCount == current.File.EditCount))
            )
            {
                return current;
            }

            IReadOnlyList<DxfItem> items = block.WalkedItems(out DxfSpace space, out int version, out bool hasColumns);

            var map = new Dictionary<string, KeyValuePair<int, int>>(items.Count, StringComparer.OrdinalIgnoreCase);
            int firstLoaded = -1;
            int lastLoaded = -1;
            int firstAdded = -1;

            for (int i = 0; i < items.Count; i++)
            {
                DxfItem item = items[i];

                if (!IsLive(item))
                {
                    continue;
                }

                if (item.First >= 0)
                {
                    if (firstLoaded < 0)
                    {
                        firstLoaded = i;
                    }

                    lastLoaded = i;
                }
                else if (firstAdded < 0)
                {
                    firstAdded = i;
                }

                map[item.Handle] = new KeyValuePair<int, int>(i, 0);
                DxfFile file = item.File;
                int records = file.RecordCount(item);

                for (int r = 1; r < records; r++)
                {
                    string followed = file.FollowerOf(item, r).Handle;

                    if (!string.IsNullOrEmpty(followed))
                    {
                        map[followed] = new KeyValuePair<int, int>(i, r);
                    }
                }
            }

            DxfFile spaceFile =
                now != null && now.Count > 0 ? now[0].File
                : items.Count > 0 ? items[0].File
                : null;
            var made = new BlockIndex
            {
                Space = space,
                Version = version,
                Items = items,
                Count = now?.Count ?? items.Count,
                HasColumns = hasColumns,
                File = spaceFile,
                FileEditCount = spaceFile?.EditCount ?? 0,
                Map = map,
                FirstLoadedIndex = firstLoaded,
                LastLoadedIndex = lastLoaded,
                FirstAddedIndex = firstAdded,
            };
            Indexes.Remove(block);
            Indexes.Add(block, made);
            return made;
        }

        /// <summary>The records of the entities of a block, in the order they were made, those erased left out.</summary>
        internal static IEnumerable<DxfItem> Items(DxfBlockTableRecord block)
        {
            IReadOnlyList<DxfItem> items = block.WalkedItems(out _, out _, out _);

            for (int i = 0; i < items.Count; i++)
            {
                if (!items[i].IsRemoved && !string.IsNullOrEmpty(items[i].Handle))
                {
                    yield return items[i];
                }
            }
        }

        #endregion

        #region entget

        private static object EntGet(LispInterpreter lisp, CadCommandSession session, DrawingState state, object[] a)
        {
            LispEntityName name = NameOf(a[0]);
            List<string> applications = null;

            if (a.Length > 1 && a[1] != null)
            {
                applications = new List<string>();
                object cell = a[1];

                // AutoCAD 2021 (C4b, probe x2, audit34): a proper list of application names; any non-nil tail is "bad list (or tail)".
                while (cell is LispCons cons)
                {
                    applications.Add(
                        cons.Car as string
                            ?? throw new LispException(
                                "not a string in the list: " + LispInterpreter.Print(cons.Car, true)
                            )
                    );
                    cell = cons.Cdr;
                }

                if (cell != null)
                {
                    throw new LispException("bad list (or tail): " + LispInterpreter.Print(cell, true));
                }
            }

            return lisp.OnOwner(() => EntGet(session, state, name, applications));
        }

        /// <summary>The list <c>entget</c> gives for an object: nil where the drawing has none by that name.</summary>
        private static object EntGet(
            CadCommandSession session,
            DrawingState state,
            LispEntityName name,
            List<string> applications
        )
        {
            string handle = state.Resolve(name.Handle, session.Document);
            DxfItem item = FindItem(session.Document, handle);

            if (item == null)
            {
                return null;
            }

            IReadOnlyList<DxfTypedValue> groups = ListedGroups(session.Document, item);
            List<KeyValuePair<int, object>> pairs = LispEntityData.Read(groups, item.Type);

            if (item.Type == "BLOCK")
            {
                pairs = BlockEntityList(session.Document, item, pairs);
            }
            else if (item.Type == "ENDBLK" && item.Space == null && item.Parent == null)
            {
                pairs = EndBlockEntityList(item, pairs);
            }
            else if (item.Parent != null || item.Space != null)
            {
                pairs = Listed(session.Document, item, pairs);
            }
            else
            {
                LispEntityData.ListAsAutoCad(item.Type, pairs);

                // A record of a table has the owner before the handle, as an entity does in AutoCAD's list.
                int handleAt = pairs.FindIndex(p => p.Key == 5);

                if (handleAt >= 0 && handleAt + 1 < pairs.Count && pairs[handleAt + 1].Key == 330)
                {
                    KeyValuePair<int, object> owner = pairs[handleAt + 1];
                    pairs[handleAt + 1] = pairs[handleAt];
                    pairs[handleAt] = owner;
                }

                if (item.Type == "TABLE")
                {
                    CountRecords(session.Document, pairs);
                }
                else if (item.Type == "LAYER")
                {
                    CompleteLayer(pairs);
                }
                else if (item.Type == "STYLE")
                {
                    // The obliquing is in radians in AutoCAD's list (0.261799 for 15 degrees), the file has it in degrees.
                    int slant = pairs.FindIndex(p => p.Key == 50);

                    if (slant >= 0)
                    {
                        pairs[slant] = StyleSlantToRadians(pairs[slant]);
                    }
                }
                else if (item.Type == "VIEW" || item.Type == "VPORT")
                {
                    // AutoCAD 2021 returns 3D points (Z = 0.0) for VIEW (10) and VPORT (10..15) in entget, while DXF and tblsearch hold 2D points.
                    for (int i = 0; i < pairs.Count; i++)
                    {
                        KeyValuePair<int, object> pair = pairs[i];

                        if (LispEntityData.IsTable2DPoint(item.Type, pair.Key) && pair.Value is double[] pt)
                        {
                            pairs[i] = LispEntityData.Pair(pair.Key, new[] { pt[0], pt[1], 0.0 });
                        }
                    }
                }
                else if (item.Type == "DICTIONARY" && !pairs.Exists(p => p.Key == 280))
                {
                    // A dictionary of the file with no flag for its owner is soft owning, (280 . 0), in AutoCAD's list.
                    int cloning = pairs.FindIndex(p => p.Key == 281);
                    pairs.Insert(cloning < 0 ? pairs.Count : cloning, LispEntityData.Pair(280, 0));
                }
                else if (item.Type == "BLOCK_RECORD")
                {
                    CompleteBlockRecord(session.Document, state, pairs);
                }
            }

            List<KeyValuePair<string, List<KeyValuePair<int, object>>>> extended = null;

            if (applications != null && applications.Count > 0)
            {
                extended = new List<KeyValuePair<string, List<KeyValuePair<int, object>>>>();

                foreach (var application in LispEntityData.ReadExtended(groups))
                {
                    string appUpper = application.Key.ToUpperInvariant();

                    if (
                        applications.Contains("*")
                        || applications.Exists(n => LispInterpreter.WildcardMatch(appUpper, n.ToUpperInvariant()))
                    )
                    {
                        extended.Add(application);
                    }
                }
            }

            return LispEntityData.ToList(new LispEntityName(handle), item.Type, pairs, extended);
        }

        #endregion

        #region entlast, entnext, handent, entupd

        // What AutoCAD 2021 lists of a BLOCK_RECORD and the file does not hold on it: the block's beginning (360) after its
        // name, and after the layout (340) the references of the block, {BLKREFS with a 331 for each, where it has any (c52).
        private static void CompleteBlockRecord(
            CadDocument document,
            DrawingState state,
            List<KeyValuePair<int, object>> pairs
        )
        {
            int named = pairs.FindIndex(p => p.Key == 2);

            if (named < 0 || !(pairs[named].Value is string name))
            {
                return;
            }

            DxfFile file = document.Database.File;
            DxfFileBlock block = file.Blocks.Values.FirstOrDefault(b =>
                string.Equals(b.Name, name, StringComparison.OrdinalIgnoreCase) && b.Head?.Handle != null
            );

            if (block != null)
            {
                pairs.Insert(named + 1, LispEntityData.Pair(360, new LispEntityName(block.Head.Handle)));
            }

            // The references of every block, found in one walk and kept until the drawing changes: a routine that lists
            // every record of a large drawing walks it once.
            if (state.References == null || state.ReferencesAt != file.EditCount)
            {
                state.References = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
                state.ReferencesAt = file.EditCount;

                foreach (DxfBlockTableRecord holder in document.Database.BlockTable)
                {
                    foreach (DxfEntity entity in holder)
                    {
                        if (entity is DxfBlockReference reference)
                        {
                            if (!state.References.TryGetValue(reference.Name, out List<string> handles))
                            {
                                state.References.Add(reference.Name, handles = new List<string>());
                            }

                            handles.Add(reference.Handle);
                        }
                    }
                }
            }

            // A record read from a file AutoCAD saved holds the list the drawing had then: the drawing's own takes its place.
            int held = pairs.FindIndex(p => p.Key == 102 && p.Value is "{BLKREFS");

            if (held >= 0)
            {
                int end = pairs.FindIndex(held + 1, p => p.Key == 102 && p.Value is "}");
                pairs.RemoveRange(held, (end < 0 ? pairs.Count : end + 1) - held);
            }

            if (!state.References.TryGetValue(name, out List<string> found))
            {
                return;
            }

            int after = pairs.FindLastIndex(p => p.Key == 340 || p.Key == 360);
            var list = new List<KeyValuePair<int, object>> { LispEntityData.Pair(102, "{BLKREFS") };
            list.AddRange(found.Select(h => LispEntityData.Pair(331, new LispEntityName(h))));
            list.Add(LispEntityData.Pair(102, "}"));
            pairs.InsertRange(after < 0 ? pairs.Count : after + 1, list);
        }

        // The border polyline of a framed MTEXT is part of the text (CadTextBorders), and no object of the walk.
        private static bool IsLive(DxfItem item) =>
            !item.IsRemoved
            && !string.IsNullOrEmpty(item.Handle)
            && !(
                item.Type == "LWPOLYLINE"
                && item.File.Database is DxfDatabase database
                && CadTextBorders.HandlesOf(database).Contains(item.Handle)
            );

        private static ulong HandleNumber(string handle) =>
            ulong.TryParse(handle, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ulong value) ? value : 0;

        private static DxfItem FirstLive(DxfBlockTableRecord block)
        {
            IReadOnlyList<DxfItem> items = IndexOf(block).Items;

            for (int i = 0; i < items.Count; i++)
            {
                if (IsLive(items[i]))
                {
                    return items[i];
                }
            }

            return null;
        }

        private static DxfItem NextLiveAfter(IReadOnlyList<DxfItem> items, int position)
        {
            for (int i = position + 1; i < items.Count; i++)
            {
                if (IsLive(items[i]))
                {
                    return items[i];
                }
            }

            return null;
        }

        /// <summary>First live file-loaded item (<see cref="DxfItem.First"/> &gt;= 0) in list order, or null.</summary>
        private static DxfItem FirstLoaded(BlockIndex index)
        {
            if (index == null || index.FirstLoadedIndex < 0)
            {
                return null;
            }

            IReadOnlyList<DxfItem> items = index.Items;

            for (int i = index.FirstLoadedIndex; i <= index.LastLoadedIndex; i++)
            {
                DxfItem item = items[i];

                if (item.First >= 0 && IsLive(item))
                {
                    return item;
                }
            }

            return null;
        }

        /// <summary>Next live file-loaded item (<see cref="DxfItem.First"/> &gt;= 0) after <paramref name="position"/> in list order, or null.</summary>
        private static DxfItem NextLoadedAfter(BlockIndex index, int position)
        {
            if (index == null || index.LastLoadedIndex < 0)
            {
                return null;
            }

            IReadOnlyList<DxfItem> items = index.Items;
            int start = Math.Max(position + 1, index.FirstLoadedIndex);

            for (int i = start; i <= index.LastLoadedIndex; i++)
            {
                DxfItem item = items[i];

                if (item.First >= 0 && IsLive(item))
                {
                    return item;
                }
            }

            return null;
        }

        /// <summary>First live session-added item (<see cref="DxfItem.First"/> &lt; 0) ordered by <c>(Handle, ItemsIndex)</c>, or null.</summary>
        private static DxfItem FirstAddedByHandle(BlockIndex index)
        {
            if (index == null || index.FirstAddedIndex < 0)
            {
                return null;
            }

            List<BlockIndex.HandleEntry> sorted = index.AddedByHandle;

            for (int i = 0; i < sorted.Count; i++)
            {
                DxfItem candidate = sorted[i].Item;

                if (IsLive(candidate))
                {
                    return candidate;
                }
            }

            return null;
        }

        /// <summary>First live session-added item across Model and active paper space in ascending <c>(Handle, Space, Index)</c> order, or null.</summary>
        private static DxfItem FirstAddedAcrossSpaces(BlockIndex modelIndex, BlockIndex paperIndex)
        {
            DxfItem modelFirst = FirstAddedByHandle(modelIndex);
            DxfItem paperFirst = FirstAddedByHandle(paperIndex);

            if (paperFirst == null)
            {
                return modelFirst;
            }

            if (modelFirst == null)
            {
                return paperFirst;
            }

            return HandleNumber(modelFirst.Handle) <= HandleNumber(paperFirst.Handle) ? modelFirst : paperFirst;
        }

        /// <summary>
        /// First live session-added item in <paramref name="index"/> strictly after <c>(threshold, itemIndex)</c> in
        /// <c>(Handle, ItemsIndex)</c> order, in O(log n). Guarantees strict forward progress even when handles are out of order.
        /// </summary>
        private static DxfItem NextAddedAfterByHandle(BlockIndex index, ulong threshold, int itemIndex)
        {
            if (index == null || index.FirstAddedIndex < 0)
            {
                return null;
            }

            List<BlockIndex.HandleEntry> sorted = index.AddedByHandle;
            int low = 0;
            int high = sorted.Count;

            while (low < high)
            {
                int mid = low + ((high - low) >> 1);
                BlockIndex.HandleEntry entry = sorted[mid];

                if (entry.Handle < threshold || (entry.Handle == threshold && entry.Index <= itemIndex))
                {
                    low = mid + 1;
                }
                else
                {
                    high = mid;
                }
            }

            for (int i = low; i < sorted.Count; i++)
            {
                DxfItem candidate = sorted[i].Item;

                if (IsLive(candidate))
                {
                    return candidate;
                }
            }

            return null;
        }

        /// <summary>
        /// First live session-added item in <paramref name="index"/> whose hex handle is above (or at/above when
        /// <paramref name="allowEqual"/>) <paramref name="threshold"/>, in O(log n).
        /// </summary>
        private static DxfItem FirstAddedWithHandleFrom(BlockIndex index, ulong threshold, bool allowEqual)
        {
            if (index == null || index.FirstAddedIndex < 0)
            {
                return null;
            }

            List<BlockIndex.HandleEntry> sorted = index.AddedByHandle;
            int low = 0;
            int high = sorted.Count;

            while (low < high)
            {
                int mid = low + ((high - low) >> 1);
                ulong key = sorted[mid].Handle;

                if (allowEqual ? key < threshold : key <= threshold)
                {
                    low = mid + 1;
                }
                else
                {
                    high = mid;
                }
            }

            for (int i = low; i < sorted.Count; i++)
            {
                DxfItem candidate = sorted[i].Item;

                if (IsLive(candidate))
                {
                    return candidate;
                }
            }

            return null;
        }

        private sealed class LastSummary
        {
            internal DxfSpace Space { get; set; }

            internal int Version { get; set; }

            internal int Count { get; set; }

            internal bool HasColumns { get; set; }

            internal DxfFile File { get; set; }

            internal int FileEditCount { get; set; }

            internal DxfItem LastAny { get; set; }

            internal DxfItem LastLoaded { get; set; }

            internal DxfItem LastAdded { get; set; }

            internal ulong LastAddedHandle { get; set; }
        }

        private static readonly ConditionalWeakTable<DxfBlockTableRecord, LastSummary> LastSummaries =
            new ConditionalWeakTable<DxfBlockTableRecord, LastSummary>();

        /// <summary>
        /// Cached last-entity summary for <c>(entlast)</c>, updated incrementally in O(1) when entities are appended to a
        /// space without building a full <see cref="BlockIndex"/> dictionary.
        /// </summary>
        private static LastSummary LastSummaryOf(DxfBlockTableRecord block)
        {
            if (block == null)
            {
                return null;
            }

            DxfSpace now = block.EntitySpace;

            if (now == null || now.Count == 0)
            {
                return null;
            }

            if (LastSummaries.TryGetValue(block, out LastSummary cached) && ReferenceEquals(cached.Space, now))
            {
                bool columnsValid =
                    !cached.HasColumns || (cached.File != null && cached.FileEditCount == cached.File.EditCount);

                if (cached.Version == now.Version && cached.Count == now.Count && columnsValid)
                {
                    if (
                        (cached.LastAny == null || IsLive(cached.LastAny))
                        && (cached.LastLoaded == null || IsLive(cached.LastLoaded))
                        && (cached.LastAdded == null || IsLive(cached.LastAdded))
                    )
                    {
                        return cached;
                    }
                }
                else if (
                    !cached.HasColumns
                    && now.Version > cached.Version
                    && now.Version - cached.Version == now.Count - cached.Count
                )
                {
                    // Pure append(s) to the tail of DxfSpace (Append increments both Count and Version by 1;
                    // Removed increments Version by 1 while decrementing Count by 1).
                    bool canAdvance = true;

                    for (int i = cached.Count; i < now.Count; i++)
                    {
                        DxfItem appended = now[i];

                        if (appended.Type == "MTEXT" && DxfBlockTableRecord.ListsLinkedColumns(appended))
                        {
                            canAdvance = false;
                            break;
                        }

                        if (!IsLive(appended))
                        {
                            continue;
                        }

                        cached.LastAny = appended;

                        if (appended.First >= 0)
                        {
                            cached.LastLoaded = appended;
                        }
                        else
                        {
                            ulong h = HandleNumber(appended.Handle);

                            if (cached.LastAdded == null || h >= cached.LastAddedHandle)
                            {
                                cached.LastAdded = appended;
                                cached.LastAddedHandle = h;
                            }
                        }
                    }

                    if (
                        canAdvance
                        && (cached.LastAny == null || IsLive(cached.LastAny))
                        && (cached.LastLoaded == null || IsLive(cached.LastLoaded))
                        && (cached.LastAdded == null || IsLive(cached.LastAdded))
                    )
                    {
                        cached.Version = now.Version;
                        cached.Count = now.Count;
                        return cached;
                    }
                }
            }

            IReadOnlyList<DxfItem> items = block.WalkedItems(out DxfSpace space, out int version, out bool hasColumns);
            DxfItem lastAny = null;
            DxfItem lastLoaded = null;
            DxfItem lastAdded = null;
            ulong lastAddedHandle = 0;

            for (int i = 0; i < items.Count; i++)
            {
                DxfItem item = items[i];

                if (!IsLive(item))
                {
                    continue;
                }

                lastAny = item;

                if (item.First >= 0)
                {
                    lastLoaded = item;
                }
                else
                {
                    ulong h = HandleNumber(item.Handle);

                    if (lastAdded == null || h >= lastAddedHandle)
                    {
                        lastAdded = item;
                        lastAddedHandle = h;
                    }
                }
            }

            DxfFile spaceFile = now[0].File;
            var made = new LastSummary
            {
                Space = space,
                Version = version,
                Count = now.Count,
                HasColumns = hasColumns,
                File = spaceFile,
                FileEditCount = spaceFile?.EditCount ?? 0,
                LastAny = lastAny,
                LastLoaded = lastLoaded,
                LastAdded = lastAdded,
                LastAddedHandle = lastAddedHandle,
            };
            LastSummaries.Remove(block);
            LastSummaries.Add(block, made);
            return made;
        }

        /// <summary>
        /// The name of the last live entity in the <c>entnext</c> walk across Model space and the active paper space
        /// (session-added entities in ascending handle order after file-loaded entities in active paper then model list
        /// order, matching AutoCAD 2021); nil for none.
        /// </summary>
        private static object EntLast(CadCommandSession session, DrawingState state)
        {
            CadDocument document = session.Document;

            if (document.CurrentSpace != null && document.CurrentSpace.IsBlockEditor)
            {
                DxfItem inEditor = LastSummaryOf(document.CurrentSpace.Block)?.LastAny;
                return inEditor == null ? null : new LispEntityName(inEditor.Handle);
            }

            LastSummary model = LastSummaryOf(document.ModelSpace.Block);
            CadSpace paperSpace = document.ActivePaperSpace();
            LastSummary paper = paperSpace != null ? LastSummaryOf(paperSpace.Block) : null;

            DxfItem chosen = null;

            if (model?.LastAdded != null && paper?.LastAdded != null)
            {
                chosen = paper.LastAddedHandle >= model.LastAddedHandle ? paper.LastAdded : model.LastAdded;
            }
            else if (paper?.LastAdded != null)
            {
                chosen = paper.LastAdded;
            }
            else if (model?.LastAdded != null)
            {
                chosen = model.LastAdded;
            }
            else
            {
                chosen = model?.LastLoaded ?? paper?.LastLoaded;
            }

            // The record added last may be one entdel brought back, which the walk has where it stood and not at its end.
            if (
                chosen != null
                && state.BroughtBack.ContainsKey(chosen.Handle)
                && StillWhereStood(document, state) is Dictionary<string, ErasedPlace> moved
                && moved.ContainsKey(chosen.Handle)
            )
            {
                return LastOfWalk(document, moved);
            }

            return chosen == null ? null : new LispEntityName(chosen.Handle);
        }

        // The last of the walk where one brought back was the record added last: a look at every object of the layouts, which
        // the next one made ends.
        private static object LastOfWalk(CadDocument document, Dictionary<string, ErasedPlace> moved)
        {
            DxfBlockTableRecord paper = document.ActivePaperSpace()?.Block;
            (int, ulong) best = (-1, 0UL);
            string found = null;

            foreach (DxfBlockTableRecord block in new[] { paper, document.ModelSpace.Block })
            {
                if (block == null)
                {
                    continue;
                }

                foreach (DxfItem item in IndexOf(block).Items)
                {
                    if (!IsLive(item))
                    {
                        continue;
                    }

                    if (!moved.TryGetValue(item.Handle, out ErasedPlace place))
                    {
                        place = new ErasedPlace(block, item.First, HandleNumber(item.Handle));
                    }

                    (int, ulong) at = WalkPlace(place, paper);

                    // The places of two differ.
                    if (at.CompareTo(best) > 0)
                    {
                        best = at;
                        found = item.Handle;
                    }
                }
            }

            return found == null ? null : new LispEntityName(found);
        }

        private static object EntNext(LispInterpreter lisp, CadCommandSession session, DrawingState state, object[] a)
        {
            LispEntityName after = a.Length > 0 ? NameOf(a[0]) : null;
            return lisp.OnOwner(() => EntNext(session, state, after));
        }

        /// <summary>
        /// The entity after the one named across Model space and the active paper space in AutoCAD 2021's measured walk
        /// order — file-loaded entities in each space's own list order (active paper space then Model space), followed by
        /// session-added entities in ascending <c>(Handle, Space, Index)</c> order, independent of whether the other space
        /// is empty and never walking non-current layouts; the records that follow a polyline or a block reference with
        /// attributes (its vertices, its attributes, its end) come first. With no name the first entity of the walk. Nil
        /// after the last. Guaranteed to visit every live entity once and terminate even when DXF handles are out of order.
        /// </summary>
        private static object EntNext(CadCommandSession session, DrawingState state, LispEntityName after)
        {
            CadDocument document = session.Document;

            if (after == null)
            {
                if (document.CurrentSpace != null && document.CurrentSpace.IsBlockEditor)
                {
                    DxfItem inEditor = FirstLive(document.CurrentSpace.Block);
                    return inEditor == null ? null : new LispEntityName(inEditor.Handle);
                }

                BlockIndex modelIndex = IndexOf(document.ModelSpace.Block);
                CadSpace paperSpace = document.ActivePaperSpace();
                BlockIndex paperIndex = paperSpace != null ? IndexOf(paperSpace.Block) : null;

                DxfItem first = FirstLoaded(paperIndex);
                DxfBlockTableRecord firstIn = paperSpace?.Block;

                if (first == null)
                {
                    first = FirstLoaded(modelIndex);
                    firstIn = document.ModelSpace.Block;
                }

                // One brought back stands where it stood: before the first read from the file, or among those added.
                if (StillWhereStood(document, state) is Dictionary<string, ErasedPlace> moved)
                {
                    if (first == null)
                    {
                        return WalkOn(document, state, new ErasedPlace(document.ModelSpace.Block, -1, 0UL), moved);
                    }

                    if (
                        FirstBefore(moved, new ErasedPlace(firstIn, first.First, 0UL), paperSpace?.Block) is string back
                    )
                    {
                        return new LispEntityName(back);
                    }
                }

                first = first ?? FirstAddedAcrossSpaces(modelIndex, paperIndex);

                return first == null ? null : new LispEntityName(first.Handle);
            }

            string handle = state.Resolve(after.Handle, document);
            DxfItem found = FindItem(document, handle);

            if (found == null)
            {
                return NextOfErased(document, state, handle);
            }

            // The BLOCK that opens a definition goes on to the first entity of the block, nil for an empty block, whose ENDBLK
            // is no entity to walk to; the ENDBLK has nothing after it (AutoCAD 2021, console, l2p2 pf).
            if (found.Type == "BLOCK" && found.Space == null && found.Parent == null)
            {
                foreach (DxfFileBlock opening in document.Database.File.Blocks.Values)
                {
                    if (
                        ReferenceEquals(opening.Head, found)
                        && document.Database.BlockTable.Has(opening.Name)
                        && document.Database.BlockTable[opening.Name] is DxfBlockTableRecord definition
                    )
                    {
                        foreach (DxfItem first in Items(definition))
                        {
                            return new LispEntityName(first.Handle);
                        }
                    }
                }

                return null;
            }

            DxfItem main = found.Parent ?? found;
            CadSpace ownerSpace = document.FindSpace(main.Handle);
            DxfBlockTableRecord block = ownerSpace?.Block
                ?? (main.Space == null ? null : DxfEntity.Of(main)?.Owner as DxfBlockTableRecord);

            if (block == null)
            {
                return null;
            }

            BlockIndex index = IndexOf(block);

            if (!index.Map.TryGetValue(main.Handle, out KeyValuePair<int, int> at))
            {
                return null;
            }

            // The records that follow the entity come first, skipping any removed followers, then the next entity.
            DxfFile file = main.File;
            int record = found.Parent == null ? 0 : found.Index;
            int count = file.RecordCount(main);

            for (int next = record + 1; next < count; next++)
            {
                DxfItem follower = file.FollowerOf(main, next);

                if (follower != null && !follower.IsRemoved && !string.IsNullOrEmpty(follower.Handle))
                {
                    return new LispEntityName(follower.Handle);
                }
            }

            if (ownerSpace != null && (document.CurrentSpace == null || !document.CurrentSpace.IsBlockEditor))
            {
                CadSpace paperSpace = document.ActivePaperSpace();
                bool isModel = ReferenceEquals(ownerSpace, document.ModelSpace);

                if (isModel || ReferenceEquals(ownerSpace, paperSpace))
                {
                    // AutoCAD 2021 walks an object entdel brought back where it stood, before those made while it was erased.
                    if (StillWhereStood(document, state) is Dictionary<string, ErasedPlace> moved)
                    {
                        if (!moved.TryGetValue(main.Handle, out ErasedPlace stood))
                        {
                            stood = new ErasedPlace(block, main.First, HandleNumber(main.Handle));

                            // Among those read from the file the next one is found at once, where none was brought back to
                            // a place between the two.
                            DxfItem read =
                                main.First >= 0 ? NextLoadedAfter(isModel ? index : IndexOf(block), at.Key) : null;

                            if (read != null && !AnyBetween(moved, stood, read, block, paperSpace?.Block))
                            {
                                return new LispEntityName(read.Handle);
                            }
                        }

                        return WalkOn(document, state, stood, moved);
                    }

                    BlockIndex modelIndex = isModel ? index : IndexOf(document.ModelSpace.Block);
                    BlockIndex paperIndex = isModel ? (paperSpace != null ? IndexOf(paperSpace.Block) : null) : index;

                    if (main.First >= 0)
                    {
                        DxfItem nextLoaded = isModel
                            ? NextLoadedAfter(modelIndex, at.Key) ?? FirstAddedAcrossSpaces(modelIndex, paperIndex)
                            : NextLoadedAfter(paperIndex, at.Key)
                                ?? FirstLoaded(modelIndex)
                                ?? FirstAddedAcrossSpaces(modelIndex, paperIndex);
                        return nextLoaded == null ? null : new LispEntityName(nextLoaded.Handle);
                    }

                    ulong currentHandle = HandleNumber(main.Handle);
                    DxfItem nextOwn = NextAddedAfterByHandle(index, currentHandle, at.Key);
                    BlockIndex otherIndex = isModel ? paperIndex : modelIndex;
                    DxfItem nextOther = FirstAddedWithHandleFrom(otherIndex, currentHandle, allowEqual: isModel);

                    if (nextOther == null)
                    {
                        return nextOwn == null ? null : new LispEntityName(nextOwn.Handle);
                    }

                    if (nextOwn == null)
                    {
                        return new LispEntityName(nextOther.Handle);
                    }

                    ulong ownHandle = HandleNumber(nextOwn.Handle);
                    ulong otherHandle = HandleNumber(nextOther.Handle);
                    bool pickOwn = isModel ? ownHandle <= otherHandle : ownHandle < otherHandle;
                    return new LispEntityName((pickOwn ? nextOwn : nextOther).Handle);
                }
            }

            DxfItem fallbackNext = NextLiveAfter(index.Items, at.Key);
            return fallbackNext == null ? null : new LispEntityName(fallbackNext.Handle);
        }

        private static object EntUpd(LispInterpreter lisp, CadCommandSession session, DrawingState state, object value)
        {
            LispEntityName name = NameOf(value);
            return lisp.OnOwner(() =>
            {
                string resolved = state.Resolve(name.Handle, session.Document);

                // Only a live graphical entity can be updated; erased entities, table records and OBJECTS items give nil (AutoCAD 2021).
                if (IsObject(session.Document, resolved))
                {
                    return null;
                }

                DxfItem item = FindItem(session.Document, resolved);

                if (
                    item == null
                    || item.IsRemoved
                    || IsRecordType(item.Type)
                    || item.Type == "BLOCK"
                    || item.Type == "ENDBLK"
                    || item.Type == "SEQEND"
                    || item.Type == "TABLE"
                    || (item.Wrapper != null && !(item.Wrapper is DxfEntity))
                    || !(DxfEntity.Of(item) is DxfEntity)
                )
                {
                    return null;
                }

                session.Document.RefreshEntity((item.Parent ?? item).Handle);
                return name;
            });
        }

        private static object HandEnt(
            LispInterpreter lisp,
            CadCommandSession session,
            DrawingState state,
            string text
        ) =>
            lisp.OnOwner(() =>
            {
                if (!TryNormalizeHandle(text, out string normalized))
                {
                    return null;
                }

                string resolved = state.Resolve(normalized, session.Document);
                DxfItem item = FindItem(session.Document, resolved);

                if (item != null)
                {
                    return new LispEntityName(item.Handle);
                }

                // An entity erased by entdel in this session can still be reached by handent and restored with entdel (AutoCAD 2021).
                return state.Erased.ContainsKey(resolved) ? new LispEntityName(resolved) : null;
            });

        /// <summary>
        /// Parses a handle string as AutoCAD 2021's <c>handent</c> does: optional leading ASCII spaces, hexadecimal digits
        /// only (no trailing whitespace, tabs, signs or 0x prefix), non-zero, at most 16 digits counting leading zeros, which are then stripped.
        /// </summary>
        internal static bool TryNormalizeHandle(string text, out string normalized)
        {
            normalized = null;

            if (string.IsNullOrEmpty(text))
            {
                return false;
            }

            int start = 0;

            while (start < text.Length && text[start] == ' ')
            {
                start++;
            }

            if (start == text.Length)
            {
                return false;
            }

            for (int i = start; i < text.Length; i++)
            {
                char c = text[i];

                if (!((c >= '0' && c <= '9') || (c >= 'A' && c <= 'F') || (c >= 'a' && c <= 'f')))
                {
                    return false;
                }
            }

            // AutoCAD 2021 caps the typed digits at 16, leading zeros included.
            if (text.Length - start > 16)
            {
                return false;
            }

            while (start < text.Length && text[start] == '0')
            {
                start++;
            }

            if (start == text.Length)
            {
                return false;
            }

            normalized = text.Substring(start);
            return true;
        }

        #endregion

        #region entdel

        private static object EntDel(LispInterpreter lisp, CadCommandSession session, DrawingState state, object value)
        {
            LispEntityName name = NameOf(value);
            return lisp.OnOwner(() => EntDel(session, state, name));
        }

        /// <summary>
        /// Erases the entity; where it is erased already and was erased by this function, brings it back.
        /// <paramref name="evenLocked"/> erases on a locked layer too, for a copy this library brought back for a while.
        /// </summary>
        internal static object EntDel(
            CadCommandSession session,
            DrawingState state,
            LispEntityName name,
            bool evenLocked = false
        )
        {
            CadDocument document = session.Document;
            string handle = state.Resolve(name.Handle, document);
            DxfEntity entity = document.FindEntity(handle);

            if (entity == null && IsObject(document, handle))
            {
                return EraseObject(session, name, handle);
            }

            if (entity == null)
            {
                if (state.Erased.TryGetValue(handle, out var kept))
                {
                    return Restore(session, state, handle, kept, evenLocked) ? name : null;
                }

                return Unerase(session, handle, evenLocked) ? name : null;
            }

            // An entity on a locked layer is not erased (AutoCAD 2021, review V6 probe p1: nil, the line stays).
            if (!evenLocked && OnLockedLayer(document, entity))
            {
                return null;
            }

            CadSpace space = document.FindSpace(handle);
            string note = (entity as DxfLeader)?.AnnotationHandle;
            ErasedPlace place = state.BroughtBack.TryGetValue(handle, out ErasedPlace before)
                ? before
                : new ErasedPlace(entity.Owner as DxfBlockTableRecord, entity.Item.First, HandleNumber(handle));
            CadClipboardData keptData = null;
            string keptExtension = null;

            try
            {
                keptData = CadCommands.CopyToClipboard(document, new[] { handle }, null);

                if (keptData != null)
                {
                    keptExtension = document.Database.File.HoldsObjects
                        ? document.Database.File.ExtensionDictionaryOf(entity.Item)
                        : null;
                }
            }
            catch (Exception exception) when (!(exception is OutOfMemoryException))
            {
                GeometryHelperLog.Warn("LispDrawing: the entity erased could not be kept to bring it back.", exception);
            }

            session.OpenLispStep();
            CadEditResult result = session.Apply(
                "ERASE",
                new[] { new CadEditRecord(CadEditRecordKind.Erased, handle) },
                s =>
                {
                    if (!s.IsHandled(handle))
                    {
                        // AutoCAD leaves the extension dictionary in the drawing, readable (probe m/entmod d1); the dictionary
                        // would go with its owner here, so it is let go of first (owner 0, until the entity is brought back).
                        if (keptExtension != null)
                        {
                            DxfFile file = s.Database.File;
                            DxfItem dictionary = file.ObjectItem(keptExtension);
                            file.SetExtensionDictionary(s.Document.FindEntity(handle).Item, null);

                            if (dictionary != null)
                            {
                                DxfField.Reown(file, dictionary, handle, "0");
                            }
                        }

                        DxfEntity gone = s.Document.FindEntity(handle);
                        NoteErased(s.Document, space.Block, new[] { gone });
                        gone.Erase();
                    }
                }
            );

            if (!result.Succeeded)
            {
                return null;
            }

            state.Gone[handle] = place;

            if (keptData != null)
            {
                state.Erased[handle] = new KeyValuePair<CadClipboardData, string>(keptData, space?.Name);

                if (keptExtension != null)
                {
                    state.Extensions[handle] = keptExtension;
                }
                else
                {
                    state.Extensions.Remove(handle);
                }

                if (note != null)
                {
                    state.Notes[handle] = note;
                }
                else
                {
                    state.Notes.Remove(handle);
                }
            }

            return name;
        }

        // What a command erased comes back under its handle, where it stood, as AutoCAD 2021's entdel brings any erased object
        // back; only while the drawing still holds it (the library keeps the objects of the last erase for OOPS).
        private static bool Unerase(CadCommandSession session, string handle, bool evenLocked)
        {
            CadDocument document = session.Document;
            DxfEntity gone = ErasedEntity(document, handle);

            if (
                gone == null
                || !gone.IsErased
                || !TryErasedByCommand(document, handle, out ErasedPlace place)
                || !(document.Spaces.FirstOrDefault(s => ReferenceEquals(s.Block, place.Block)) is CadSpace space)
                || document.Database.UneraseRefusal(gone) != null
                // As a live one, an erased object of a locked layer is left (AutoCAD 2021: nil).
                || (!evenLocked && OnLockedLayer(document, gone))
            )
            {
                return false;
            }

            session.OpenLispStep();
            bool back = session
                .Apply("ERASE", null, s =>
                {
                    // As OOPS: nothing held back while it comes back, or a layout made this session saves it twice.
                    s.Database.File.StopBulkPlace();
                    s.Database.UneraseObjects(new[] { gone });
                    s.Unerased(space, gone);
                })
                .Succeeded;

            if (back)
            {
                session.NoteRevived(handle);
            }

            return back;
        }

        /// <summary>
        /// Where an entity stands in the walk of <c>entnext</c>: its block, the place of its first record in the file it was
        /// read from (-1 for one added since) and its handle.
        /// </summary>
        internal readonly struct ErasedPlace
        {
            internal ErasedPlace(DxfBlockTableRecord block, int first, ulong handle)
            {
                Block = block;
                First = first;
                Handle = handle;
            }

            internal DxfBlockTableRecord Block { get; }

            internal int First { get; }

            internal ulong Handle { get; }
        }

        // The entities the commands that erase (ERASE, BLOCK and WBLOCK, which take their objects, EXPLODE and JOIN) took out
        // of a drawing,
        // kept as they are, so that a command that erases 20,000 pays nothing for a walk that may never be asked: their places
        // are worked out when entnext first asks for one of them.
        private sealed class CommandErased
        {
            internal List<KeyValuePair<DxfBlockTableRecord, IReadOnlyList<DxfEntity>>> Waiting { get; } =
                new List<KeyValuePair<DxfBlockTableRecord, IReadOnlyList<DxfEntity>>>();

            internal Dictionary<string, ErasedPlace> Places { get; } =
                new Dictionary<string, ErasedPlace>(StringComparer.OrdinalIgnoreCase);

            internal Dictionary<string, DxfEntity> Entities { get; } =
                new Dictionary<string, DxfEntity>(StringComparer.OrdinalIgnoreCase);
        }

        private static readonly ConditionalWeakTable<CadDocument, CommandErased> ErasedByCommands =
            new ConditionalWeakTable<CadDocument, CommandErased>();

        /// <summary>Keeps what a command erased from a space, for <c>entnext</c> of one of them.</summary>
        internal static void NoteErased(
            CadDocument document,
            DxfBlockTableRecord block,
            IReadOnlyList<DxfEntity> entities
        )
        {
            CommandErased erased = ErasedByCommands.GetValue(document, _ => new CommandErased());

            lock (erased)
            {
                erased.Waiting.Add(new KeyValuePair<DxfBlockTableRecord, IReadOnlyList<DxfEntity>>(block, entities));
            }
        }

        /// <summary>
        /// The object a command or <c>entdel</c> erased that had a handle, as it was, for what AutoCAD 2021 still reads of an
        /// erased object (<c>getpropertyvalue</c>); null where none was kept.
        /// </summary>
        internal static DxfEntity ErasedEntity(CadDocument document, string handle)
        {
            if (!ErasedByCommands.TryGetValue(document, out CommandErased erased))
            {
                return null;
            }

            lock (erased)
            {
                DxfEntity found = null;

                // The last erased of that handle: one brought back and erased again has two.
                foreach (KeyValuePair<DxfBlockTableRecord, IReadOnlyList<DxfEntity>> batch in erased.Waiting)
                {
                    foreach (DxfEntity entity in batch.Value)
                    {
                        if (string.Equals(entity.Item.Handle, handle, StringComparison.OrdinalIgnoreCase))
                        {
                            found = entity;
                        }
                    }
                }

                return found ?? (erased.Entities.TryGetValue(handle, out DxfEntity kept) ? kept : null);
            }
        }

        private static bool TryErasedByCommand(CadDocument document, string handle, out ErasedPlace place)
        {
            place = default;

            if (!ErasedByCommands.TryGetValue(document, out CommandErased erased))
            {
                return false;
            }

            lock (erased)
            {
                // In the order they were erased, so that one erased twice (brought back between) has its last place.
                foreach (KeyValuePair<DxfBlockTableRecord, IReadOnlyList<DxfEntity>> batch in erased.Waiting)
                {
                    foreach (DxfEntity entity in batch.Value)
                    {
                        string had = entity.Item.Handle;

                        if (!string.IsNullOrEmpty(had))
                        {
                            erased.Places[had] = new ErasedPlace(batch.Key, entity.Item.First, HandleNumber(had));
                            erased.Entities[had] = entity;
                        }
                    }
                }

                erased.Waiting.Clear();
                return erased.Places.TryGetValue(handle, out place);
            }
        }

        // The entities brought back in this reading of the drawing, each with the place it stood at in it, which is not where it
        // was put; null where there is none. One of a reading before an UNDO or a REDO stands where the reading has it, and a
        // place counted in that reading's order says nothing in this one.
        private static Dictionary<string, ErasedPlace> StillWhereStood(CadDocument document, DrawingState state)
        {
            Dictionary<string, ErasedPlace> moved = null;

            foreach (KeyValuePair<string, DxfItem> back in state.BroughtBackAs)
            {
                if (
                    !state.BroughtBack.TryGetValue(back.Key, out ErasedPlace place)
                    || !ReferenceEquals(FindItem(document, back.Key), back.Value)
                    || !(back.Value.Space != null && DxfEntity.Of(back.Value)?.Owner is DxfBlockTableRecord owner)
                    || (place.First >= 0 && !ReferenceEquals(place.Block, owner))
                )
                {
                    continue;
                }

                if (moved == null)
                {
                    moved = new Dictionary<string, ErasedPlace>(StringComparer.OrdinalIgnoreCase);
                }

                moved[back.Key] = new ErasedPlace(owner, place.First, place.Handle);
            }

            return moved;
        }

        // What entnext gives of an erased entity: the first that stands after where it stood, as AutoCAD 2021 walks on from
        // it, whether it was there then or was made since. Looked for when it is asked, so that erasing costs no walk.
        private static object NextOfErased(CadDocument document, DrawingState state, string handle)
        {
            if (
                !(
                    state.Gone.TryGetValue(handle, out ErasedPlace gone)
                    || TryErasedByCommand(document, handle, out gone)
                )
                || gone.Block == null
            )
            {
                return null;
            }

            // Noted in the drawing as it was before an UNDO or a REDO read it again: its block and places are of that reading.
            DxfBlockTable blocks = document.Database.BlockTable;

            if (!blocks.Has(gone.Block.Name) || !ReferenceEquals(blocks[gone.Block.Name], gone.Block))
            {
                return NextAfterReading(document, gone);
            }

            return WalkOn(document, state, gone, state.BroughtBack);
        }

        // The one brought back that stood earliest of those before a place; null where none did.
        private static string FirstBefore(
            Dictionary<string, ErasedPlace> moved,
            ErasedPlace read,
            DxfBlockTableRecord paper
        )
        {
            (int, ulong) best = WalkPlace(read, paper);
            string found = null;

            // The places of two differ, so the order of the dictionary decides nothing.
            foreach (KeyValuePair<string, ErasedPlace> back in moved)
            {
                (int, ulong) at = WalkPlace(back.Value, paper);

                if (at.CompareTo(best) < 0)
                {
                    best = at;
                    found = back.Key;
                }
            }

            return found;
        }

        // Whether one brought back stood between a place and a record read from the file after it, in the same block.
        private static bool AnyBetween(
            Dictionary<string, ErasedPlace> moved,
            ErasedPlace from,
            DxfItem to,
            DxfBlockTableRecord block,
            DxfBlockTableRecord paper
        )
        {
            (int, ulong) low = WalkPlace(from, paper);
            (int, ulong) high = WalkPlace(new ErasedPlace(block, to.First, 0UL), paper);

            // Whether any is there does not depend on the order of the dictionary.
            foreach (ErasedPlace place in moved.Values)
            {
                (int, ulong) at = WalkPlace(place, paper);

                if (at.CompareTo(low) > 0 && at.CompareTo(high) < 0)
                {
                    return true;
                }
            }

            return false;
        }

        // The first of the walk after a place, one brought back at the place it stood.
        private static object WalkOn(
            CadDocument document,
            DrawingState state,
            ErasedPlace gone,
            Dictionary<string, ErasedPlace> broughtBack
        )
        {
            DxfBlockTableRecord model = document.ModelSpace.Block;
            DxfBlockTableRecord paper = document.ActivePaperSpace()?.Block;
            bool spaces = gone.Block == model || gone.Block == paper;
            BlockIndex own = IndexOf(gone.Block);
            BlockIndex second =
                !spaces ? null
                : gone.Block == model ? (paper == null ? null : IndexOf(paper))
                : own;
            BlockIndex first =
                !spaces ? own
                : gone.Block == model ? own
                : IndexOf(model);
            DxfItem next = null;

            if (gone.First >= 0)
            {
                next = LoadedAfter(own, gone.First);

                if (next == null && spaces && gone.Block != model)
                {
                    next = FirstLoaded(first);
                }
            }

            ulong threshold = gone.First >= 0 ? 0UL : gone.Handle;

            // Those added, by their handle, after all that were read.
            while (next == null || broughtBack.ContainsKey(next.Handle))
            {
                if (next != null && next.First < 0)
                {
                    threshold = HandleNumber(next.Handle);
                }

                DxfItem added = FirstAddedWithHandleFrom(first, threshold, allowEqual: false);
                DxfItem other = FirstAddedWithHandleFrom(second, threshold, allowEqual: false);

                if (other != null && (added == null || HandleNumber(other.Handle) < HandleNumber(added.Handle)))
                {
                    added = other;
                }

                next = added;

                if (next == null)
                {
                    break;
                }
            }

            // One brought back whose old place lies between the erased one and what was found.
            // No object has the handle 0: the start of the walk, before those read from the file too.
            (int, ulong) at = gone.First < 0 && gone.Handle == 0UL ? (-1, 0UL) : WalkPlace(gone, paper);
            (int, ulong) best =
                next == null
                    ? (int.MaxValue, ulong.MaxValue)
                    : WalkPlace(new ErasedPlace(Of(next, paper), next.First, HandleNumber(next.Handle)), paper);
            string found = next?.Handle;

            foreach (KeyValuePair<string, ErasedPlace> back in broughtBack)
            {
                (int, ulong) place = WalkPlace(back.Value, paper);
                bool inWalk = spaces
                    ? back.Value.Block == model || back.Value.Block == paper
                    : back.Value.Block == gone.Block;

                // The places of two differ, so the order of the dictionary decides nothing.
                if (
                    inWalk
                    && place.CompareTo(at) > 0
                    && place.CompareTo(best) < 0
                    && FindItem(document, back.Key) != null
                )
                {
                    best = place;
                    found = back.Key;
                }
            }

            return found == null ? null : new LispEntityName(found);

            DxfBlockTableRecord Of(DxfItem item, DxfBlockTableRecord layout) =>
                !spaces ? gone.Block
                : layout != null && IndexOf(layout).Map.ContainsKey(item.Handle) ? layout
                : model;
        }

        // Of a drawing read again, the object of the walk that stood next after the erased one in the reading it was noted
        // in and lives still: the walk keeps its order through a reading, whatever the handles (a DXF of another program may
        // give them in none). Where none does, the first made since, by its handle. Those of both layouts where it stood in
        // a layout.
        private static object NextAfterReading(CadDocument document, ErasedPlace gone)
        {
            string owner = gone.Block.Handle;
            DxfBlockTableRecord model = document.ModelSpace.Block;
            DxfBlockTableRecord paper = document.ActivePaperSpace()?.Block;
            DxfBlockTableRecord block = document
                .Database.BlockTable.Cast<DxfBlockTableRecord>()
                .FirstOrDefault(b => string.Equals(b.Handle, owner, StringComparison.OrdinalIgnoreCase));

            if (block == null)
            {
                return null;
            }

            var walked = new List<DxfBlockTableRecord> { block };

            if (paper != null && (block == model || block == paper))
            {
                walked = new List<DxfBlockTableRecord> { paper, model };
            }

            // The living of the layouts, by handle.
            var living = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (DxfBlockTableRecord each in walked)
            {
                foreach (DxfItem item in IndexOf(each).Items)
                {
                    if (IsLive(item))
                    {
                        living.Add(item.Handle);
                    }
                }
            }

            (int, ulong) at = (gone.First < 0 ? 1 : 0, gone.First < 0 ? gone.Handle : (ulong)gone.First);
            (int, ulong) best = (int.MaxValue, ulong.MaxValue);
            var then = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string found = null;

            // The items of the reading before, those erased from it among them.
            foreach (DxfItem item in gone.Block.WalkedItems(out _, out _, out _))
            {
                if (string.IsNullOrEmpty(item.Handle))
                {
                    continue;
                }

                then.Add(item.Handle);
                (int, ulong) place = item.First < 0 ? (1, HandleNumber(item.Handle)) : (0, (ulong)item.First);

                if (place.CompareTo(at) > 0 && place.CompareTo(best) < 0 && living.Contains(item.Handle))
                {
                    best = place;
                    found = item.Handle;
                }
            }

            if (found == null)
            {
                // Handles of two living objects differ, so the order of the set decides nothing.
                ulong lowest = ulong.MaxValue;

                foreach (string handle in living)
                {
                    ulong number = HandleNumber(handle);

                    if (number > gone.Handle && number < lowest && !then.Contains(handle))
                    {
                        lowest = number;
                        found = handle;
                    }
                }
            }

            return found == null ? null : new LispEntityName(found);
        }

        // The order of a place in the walk: those read from the file of the layout, then of model space, then those added by
        // their handle.
        private static (int, ulong) WalkPlace(ErasedPlace place, DxfBlockTableRecord paper) =>
            place.First < 0 ? (2, place.Handle) : (place.Block == paper ? 0 : 1, (ulong)place.First);

        // The first live record read from the file after a place in it.
        private static DxfItem LoadedAfter(BlockIndex index, int place)
        {
            if (index.LastLoadedIndex < 0)
            {
                return null;
            }

            for (int i = index.FirstLoadedIndex; i <= index.LastLoadedIndex; i++)
            {
                DxfItem item = index.Items[i];

                if (item.First > place && IsLive(item))
                {
                    return item;
                }
            }

            return null;
        }

        /// <summary>Whether an entity is on a locked layer, which <c>entmod</c> and <c>entdel</c> leave as it is.</summary>
        private static bool OnLockedLayer(CadDocument document, DxfEntity entity) =>
            entity != null && CadLayerEditor.IsLocked(document.Database, entity.Layer);

        /// <summary>Puts an entity <c>entdel</c> erased back in the space it stood in, as OOPS does; it has a new handle, which the old name reaches.</summary>
        private static bool Restore(
            CadCommandSession session,
            DrawingState state,
            string handle,
            KeyValuePair<CadClipboardData, string> kept,
            bool evenLocked
        )
        {
            CadDocument document = session.Document;
            CadSpace space = Find(document, kept.Value);
            DxfDatabase fragment;

            try
            {
                fragment = DxfDatabase.ParseState(kept.Key.Drawing);
            }
            catch (Exception exception) when (!(exception is OutOfMemoryException))
            {
                GeometryHelperLog.Warn("LispDrawing: the entity erased could not be read back.", exception);
                return false;
            }

            var held = new List<DxfEntity>();

            foreach (DxfEntity entity in fragment.ModelSpace)
            {
                held.Add(entity);
            }

            // Erased before its layer was locked, it is left as a live one on that layer is (AutoCAD 2021: nil).
            if (!evenLocked && held.Count > 0 && CadLayerEditor.IsLocked(document.Database, held[0].Layer))
            {
                return false;
            }

            // A leader's note was copied with it. The note still stands in the drawing, so the copy's own is let go of, and the
            // leader brought back is pointed at the one that stands, as AutoCAD 2021 brings it back.
            foreach (DxfLeader leader in held.OfType<DxfLeader>().ToList())
            {
                DxfEntity own = leader.Annotation;

                if (own != null)
                {
                    leader.PointToNone();
                    held.Remove(own);
                    own.Erase();
                }
            }

            // The copy of the drawing the entity was kept in holds the dictionary it had, and the clone brings a dictionary of its
            // own from it: the dictionary it was erased with is given back below, so the one of the fragment is let go of first.
            if (held.Count > 0 && state.Extensions.ContainsKey(handle) && fragment.File.HoldsObjects)
            {
                fragment.File.SetExtensionDictionary(held[0].Item, null);
            }

            string made = null;
            session.OpenLispStep();
            CadEditResult result = session.Apply("ERASE", null, s =>
            {
                foreach (DxfEntity copy in fragment.WblockCloneObjects(held, space.Block))
                {
                    if (!string.IsNullOrEmpty(copy.Handle) && !copy.IsErased)
                    {
                        s.Added(space, copy);
                        if (made == null && state.Extensions.TryGetValue(handle, out string extension))
                        {
                            GiveExtensionBack(copy.Item, "0", extension);
                        }

                        made = made ?? copy.Handle;

                        if (
                            copy is DxfLeader leader
                            && state.Notes.TryGetValue(handle, out string note)
                            && s.Document.FindEntity(state.Resolve(note, s.Document)) is DxfEntity annotation
                        )
                        {
                            leader.Annotation = annotation;
                        }
                    }
                }
            });

            if (!result.Succeeded || made == null)
            {
                return false;
            }

            state.Erased.Remove(handle);
            state.Extensions.Remove(handle);
            state.Notes.Remove(handle);
            state.Rename(handle, made);

            if (state.Gone.TryGetValue(handle, out ErasedPlace place))
            {
                state.BroughtBack[made] = place;
                state.BroughtBackAs[made] = FindItem(document, made);
            }

            return true;
        }

        private static CadSpace Find(CadDocument document, string name)
        {
            foreach (CadSpace space in document.Spaces)
            {
                if (string.Equals(space.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    return space;
                }
            }

            return document.WorkingSpace;
        }

        #endregion

        #region entmod

        /// <summary>Ensures an entity data list passed to <c>entmake</c>, <c>entmakex</c> or <c>entmod</c> is nil or a proper list.</summary>
        private static void EnsureEntityList(object list)
        {
            object cell = list;

            while (cell is LispCons cons)
            {
                cell = cons.Cdr;
            }

            if (cell != null)
            {
                throw new LispException("bad list in entity tail: " + LispInterpreter.Print(cell, true));
            }
        }

        /// <summary>
        /// Changes an entity to the groups of a list, as <c>entmod</c> does: the list has the entity's name (group -1), and the groups
        /// it gives replace those of the same code, which the entity has in the order of its record, a group the entity lacks is put
        /// where AutoCAD's list has it. The groups AutoCAD derives are not taken: the handle, the owner, the space (67, 410) and the
        /// subclass markers. Gives the list, or nil where the list has no name, the entity is not there, its type is changed,
        /// or a value is of the wrong kind.
        /// </summary>
        private static object EntMod(LispInterpreter lisp, CadCommandSession session, DrawingState state, object list)
        {
            EnsureEntityList(list);

            // Check for an XRECORD before LispEntityData.TryRead so invalid XRECORD group values raise "bad DXF group" (AutoCAD 2021).
            DxfItem earlyItem = TryFindNamedItem(session.Document, state, list);

            if (earlyItem != null && earlyItem.Type == "XRECORD")
            {
                return ModifyRecord(lisp, session, earlyItem, null, list);
            }

            if (!LispEntityData.ReadEntityList(list, out List<KeyValuePair<int, object>> given))
            {
                return null;
            }

            int namePair = given.FindIndex(p => p.Key == -1);

            if (namePair < 0 || !(given[namePair].Value is LispEntityName name))
            {
                return null;
            }

            CadDocument document = session.Document;
            string handle = state.Resolve(name.Handle, document);
            DxfItem item = FindItem(document, handle);
            DxfItem owner =
                item?.Parent != null && (item.Type == "ATTRIB" || item.Type == "VERTEX") ? item.Parent : null;

            if (item != null && item.Type == "TABLE")
            {
                return ModifyTable(lisp, session, item, given, list);
            }

            if (IsModifiableRecord(item))
            {
                return ModifyRecord(lisp, session, item, given, list);
            }

            // What is no entity is changed as the object it is: DxfEntity.Of would take it for an entity.
            if (item != null && (item.Type == "BLOCK_RECORD" || IsObject(document, handle)))
            {
                return ModifyObject(lisp, session, state, item, given, list);
            }

            string rootHandle = owner?.Handle ?? handle;
            bool inBlock = item != null && !IsObject(document, rootHandle) && document.FindEntity(rootHandle) == null;
            DxfEntity entity = item == null ? null : DxfEntity.Of(item) as DxfEntity;

            if (
                entity == null
                || (
                    item.Parent != null
                    && (
                        owner == null
                        || owner.Type != (item.Type == "VERTEX" ? "POLYLINE" : "INSERT")
                        || owner.Parent != null
                        || owner.Space == null
                    )
                )
            )
            {
                return null;
            }

            RejectInvalidNegativeGroups(given);

            // An entity on a locked layer, or whose owner is, is not changed (AutoCAD 2021, review V6 probe p1: nil, nothing made).
            if (OnLockedLayer(document, entity) || (owner != null && OnLockedLayer(document, DxfEntity.Of(owner))))
            {
                return null;
            }

            given = Forwards(given);

            if (
                !MatchesItemType(given, item.Type)
                || !MatchesItemHandle(given, item.Type, item.Handle)
                || given.Exists(p => p.Key == 999 || p.Key == -4 || p.Key == -5)
            )
            {
                return null;
            }

            if (RefusedByMarkers(item.Type, given))
            {
                return null;
            }

            // A list of common properties alone, with no (100 . "AcDbEntity"), is answered and changes nothing on the kinds of
            // entity that came after R12: AutoCAD 2021 gives the list for (entmod (list (cons -1 spline) '(62 . 2))) and leaves the
            // spline's colour, where it recolours a LINE, a CIRCLE or an INSERT so.
            if (
                NeedsEntityMarker(item.Type)
                && given.TrueForAll(p => IsCommonGroup(p.Key) || (HasBodyOfItsOwn(item.Type) && IsOfEveryEntity(p.Key)))
            )
            {
                return list;
            }

            // With xdata and no marker, the xdata alone is taken: (-1 . spline) (62 . 1) (-3 ...) leaves the spline's colour.
            if (
                NeedsEntityMarker(item.Type)
                && given.Exists(p => p.Key == -3)
                && given.TrueForAll(p => p.Key == -3 || IsCommonGroup(p.Key))
            )
            {
                given = given.FindAll(p => p.Key is -3 or -1 or 0 or 5);
            }

            // A multiline attribute's lines are changed apart from the attribute: their groups repeat its codes.
            List<KeyValuePair<int, object>> givenLines = null;
            var head = new List<KeyValuePair<int, object>>(given);

            if ((item.Type == "ATTRIB" || item.Type == "ATTDEF") && given.Exists(p => p.Key == 101))
            {
                if (!HasLineMarkers(item.Type, given))
                {
                    return null;
                }

                givenLines = TakeLines(item.Type, head);
            }

            List<KeyValuePair<int, object>> record = LispEntityData.Read(ListedGroups(document, item), item.Type);
            List<KeyValuePair<int, object>> heldLines = TakeLines(item.Type, record);

            if (heldLines != null && givenLines == null)
            {
                TakeHeadOfLines(head, false);
            }

            List<KeyValuePair<int, object>> changes = EntityChangesOf(head);
            CompletePoints(item.Type, changes);
            LeaveOutEmbedded(item.Type, changes);

            // A plain INSERT is given no columns nor rows: AutoCAD 2021 stops on such a list (console), and a record of
            // AcDbBlockReference with a 70 of 3 is one it does not open.
            if (item.Type == "INSERT" && !(DxfEntity.Of(item) is DxfMInsertBlock))
            {
                changes.RemoveAll(p => MInsertCodes.Contains(p.Key));
            }
            else if (item.Type == "INSERT")
            {
                // A count of 0 is written 1, as PrepareInsert writes it.
                for (int i = 0; i < changes.Count; i++)
                {
                    if ((changes[i].Key == 70 || changes[i].Key == 71) && changes[i].Value is int none && none == 0)
                    {
                        changes[i] = LispEntityData.Pair(changes[i].Key, 1);
                    }
                }
            }

            if (item.Type == "BLOCK" && !TryBlockChanges(document, item, given, changes))
            {
                return null;
            }

            // AutoCAD 2021 (probe-r2b, probe-r3): a partial HATCH list carrying body groups or AcDbHatch
            // without the core hatch structure (pattern name 2, solid flag 70, loop count 91) is refused (nil).
            if (
                item.Type == "HATCH"
                && (HasMarker(given, "AcDbHatch") || changes.Exists(p => !LispEntityData.IsHeadCode(p.Key)))
                && (!Has(changes, 2) || !Has(changes, 70) || !Has(changes, 91))
            )
            {
                return null;
            }

            if (!Fits(document, item.Type, changes, DxfEntity.Of(item)?.Linetype))
            {
                return null;
            }

            if (!TryXdata(lisp, document, given, out XdataChange xdata))
            {
                return null;
            }

            if (xdata != null && XdataExceedsLimit(lisp, MergedXdata(item.File, item, xdata)))
            {
                return null;
            }

            if (item.Type == "ELLIPSE" && !NormalizeEllipseParameters(record, changes))
            {
                return null;
            }

            DefaultRadius(lisp, item.Type, changes);
            TurnObliquing(item.Type, changes);

            List<KeyValuePair<int, object>> listedLines = null;
            Placement solid = null;

            // What entget listed and the list gives back as it was is left out where putting it back would change the record.
            if (item.Type != "BLOCK")
            {
                List<KeyValuePair<int, object>> whole = Listed(
                    document,
                    item,
                    LispEntityData.Read(ListedGroups(document, item), item.Type)
                );
                listedLines = TakeLines(item.Type, whole);

                if (IsSolidType(item.Type) && !TakeSolidLines(session, item.Type, given, whole, changes, out solid))
                {
                    return null;
                }

                List<KeyValuePair<int, object>> listed = EntityChangesOf(whole);
                CompletePoints(item.Type, listed);
                LispEntityData.LeaveOutListed(item.Type, record, listed, changes);
            }

            LispEntityData.TurnMText(item.Type, record, changes);
            var recordBefore = new List<KeyValuePair<int, object>>(record);
            LispEntityData.Apply(item.Type, record, changes);
            LispEntityData.KeepFlatPoints(recordBefore, record);

            if (IsDimensionType(item.Type) && changes.Exists(p => p.Key == 70))
            {
                KeepDimensionKind(entity as DxfDimension, recordBefore, record);
            }

            // A spline of fit points is fitted to them again, whatever knots the list gives. Knots that fall in one of control
            // points make no spline: AutoCAD 2021 refuses a file that has them ("Bad spline data").
            if (
                item.Type == "SPLINE"
                && (
                    !FitSplineAgain(entity as DxfSpline, recordBefore, record, given)
                    || !LispEntityData.KnotsRise(record)
                )
            )
            {
                return null;
            }

            // AutoCAD 2021 never finishes opening the file of an LWPOLYLINE with a negative number of vertices.
            if (item.Type == "LWPOLYLINE" && given.Exists(IsNegativeVertexCount))
            {
                return null;
            }

            if (
                item.Type == "MLINE"
                && ((given.Exists(p => p.Key == 11) && !MlineElementsFit(given)) || !MlineElementsFit(record))
            )
            {
                return null;
            }

            List<KeyValuePair<int, string>> lines = null;

            if (heldLines != null || givenLines != null)
            {
                // An attribute of one line becomes one of several by a list that has them.
                lines =
                    heldLines == null
                        ? LineGroups(document, item.Type, record, givenLines)
                        : ChangedLines(document, item.Type, heldLines, listedLines, givenLines, recordBefore, record);

                if (lines == null)
                {
                    return null;
                }
            }

            CadSpace targetSpace = owner == null && !inBlock ? TargetSpaceOf(document, handle, given) : null;
            string failure = null;
            session.OpenLispStep();
            // An entity of a block definition draws through the references to the block: only they are drawn again, as REFCLOSE
            // draws them, and no space is drawn whole. A block named by no space of the file is drawn again whole, as before.
            string blockName = inBlock ? (owner ?? item).Space?.Block?.Name : null;
            CadEditRecord plannedRecord =
                inBlock
                    ? new CadEditRecord(CadEditRecordKind.TableChanged, null, "Modify BLOCK", null, blockName)
                    {
                        RedrawsUsersOfBlock = !string.IsNullOrEmpty(blockName),
                        KeepsNames = !CadBlockNaming.CanName(item.Type),
                    }
                : targetSpace != null
                    ? new CadEditRecord(CadEditRecordKind.Erased, handle)
                    {
                        ReplacesObject = true,
                        LeavesConstraints = true,
                    }
                : new CadEditRecord(CadEditRecordKind.Reshaped, owner?.Handle ?? handle);
            CadEditResult result = session.Apply(
                "ENTMOD",
                new[] { plannedRecord },
                s =>
                {
                    if (!inBlock && s.IsHandled(owner?.Handle ?? handle))
                    {
                        return;
                    }

                    // An attribute is written through its block reference, as the Properties palette writes it.
                    DxfEntity target =
                        inBlock ? entity
                        : owner == null ? s.Document.FindEntity(handle)
                        : item.Type == "VERTEX" ? entity
                        : AttributeOf(s.Document, owner, handle);

                    if (target == null)
                    {
                        failure = "The attribute is not there.";
                        return;
                    }

                    List<KeyValuePair<int, string>> was = null;
                    List<DxfTypedValue> wasData = null;

                    if (target is DxfDimension)
                    {
                        was = LispEntityData.ToGroups(
                            target.Item.Type,
                            LispEntityData.Read(target.Item.Groups, target.Item.Type)
                        );
                        wasData = new List<DxfTypedValue>(target.Item.File.XDataOf(target.Item));
                    }

                    // AutoCAD 2021 keeps an attribute's 50 of more than a turn (90 rad) where the list is the whole one.
                    List<KeyValuePair<int, string>> written = LispEntityData.ToGroups(
                        target.Item.Type,
                        record,
                        target.Item.Type is "ATTRIB" or "ATTDEF" && HasMarker(given, "AcDbText")
                    );

                    if (target is DxfMText)
                    {
                        written.AddRange(LispEntityData.EmbeddedAfter(target.Item.Groups, recordBefore, record));
                    }

                    if (lines != null)
                    {
                        written.AddRange(lines);
                    }

                    written = WrittenGroups(s.Document, target.Item, written);

                    if (written == null)
                    {
                        failure = "The table's cells cannot be written in this version.";
                        return;
                    }

                    // An annotative object is changed at the annotation scale of its space, as entget listed it (AutoCAD 2021).
                    Action keptScales = target is DxfDimension shown ? CadCommands.KeepContexts(shown) : null;
                    bool placed = CadCommands.AtShownScale(s.Document, target, () =>
                        target.Item.File.ReplaceTail(target.Item, 0, written)
                    );

                    // The flags of a spline are settled where the list changed its curve; another change leaves them, but
                    // for a periodic spline, which AutoCAD 2021 gives as not periodic after any entmod (70 2059 is 11).
                    if (
                        target is DxfSpline curve
                        && (
                            curve.IsPeriodic
                            || SplineBodyCodes.Any(code => !LispEntityData.SameGroups(record, recordBefore, code))
                        )
                    )
                    {
                        // A list in the periodic form, a knot for each point and one more, AutoCAD 2021 takes as periodic.
                        CadSplines.Settle(target.Item, !curve.ReadRecord(false));
                    }

                    if (solid != null)
                    {
                        GiveSolid(target.Item, solid(s, s.Database.ModelSpace, null));
                    }

                    if (xdata != null)
                    {
                        WriteXdata(target.Item.File, target.Item, xdata);
                    }

                    if (target is DxfDBText text && !placed)
                    {
                        // A text is placed again only for a group that places it: its letters are measured by the fonts at hand,
                        // and a Fit text whose font is missing came out wider for a new colour alone.
                        // An ATTRIB keeps the first point a list with its lines gives it (AutoCAD 2021).
                        if (
                            (givenLines == null || item.Type == "ATTDEF")
                            && PlacingCodes.Any(code => !LispEntityData.SameGroups(record, recordBefore, code))
                        )
                        {
                            PlaceDefaultContext(s.Document, text, written);
                            AlignText(s.Document, text);
                        }
                    }
                    else if (
                        target is DxfDimension changed
                        && changed.DimBlock != null
                        && changed.DimBlock.IsAnonymous
                        && !CadCommands.Redraw(changed, s.Database)
                    )
                    {
                        // A dimension whose picture cannot be made (parallel lines, an arc point on the vertex, or a non-finite
                        // span) is given back as it was, with no new *D block made, so the answer nil and the drawing agree. One
                        // with no anonymous picture block has nothing to draw and keeps the change.
                        target.Item.File.ReplaceTail(target.Item, 0, was);
                        target.Item.File.SetXData(target.Item, wasData);
                        keptScales?.Invoke();
                        failure = "The dimension cannot be drawn with the groups it was given.";
                        return;
                    }

                    // The layer a change names is made inside the edit, once it is sure to stay, so that an edit refused leaves no layer.
                    foreach (KeyValuePair<int, object> change in changes)
                    {
                        if (change.Key == 8)
                        {
                            // A layer made here is one that entities already drawn named without it: every space is drawn again.
                            if (!s.Database.LayerTable.Has((string)change.Value))
                            {
                                plannedRecord.RedrawsUsersOfBlock = false;
                            }

                            EnsureLayer(s.Document, (string)change.Value);
                        }
                    }

                    // A note of a block definition takes its leader with it, which no edit of a space follows.
                    if (inBlock && target is DxfEntity note && !string.IsNullOrEmpty(blockName))
                    {
                        CadLeaderNotes.FollowInBlock(s.Database.BlockTable[blockName], note);
                    }

                    if (targetSpace != null)
                    {
                        // As AutoCAD 2021 does, the entity keeps its handle, and what is tied to it keeps its tie.
                        targetSpace.Block.AssumeOwnershipOf(new[] { target });
                        s.AddedAgain(targetSpace, target);
                    }
                },
                deferNotices: true
            );

            if (result.Succeeded && failure == null)
            {
                session.DeferLispNotices(result.Notices);

                return list;
            }

            return null;
        }

        /// <summary>The attribute of a block reference with a handle, found through the reference; null where it is not there or is erased.</summary>
        private static DxfAttributeReference AttributeOf(CadDocument document, DxfItem owner, string handle)
        {
            if (!(document.FindEntity(owner.Handle) is DxfBlockReference insert))
            {
                return null;
            }

            foreach (DxfAttributeReference attribute in insert.AttributeCollection)
            {
                if (!attribute.IsErased && string.Equals(attribute.Handle, handle, StringComparison.OrdinalIgnoreCase))
                {
                    return attribute;
                }
            }

            return null;
        }

        /// <summary>Finds the DXF item named by group -1 in a raw association list, or null.</summary>
        private static DxfItem TryFindNamedItem(CadDocument document, DrawingState state, object list)
        {
            for (object cell = list; cell is LispCons cons; cell = cons.Cdr)
            {
                if (cons.Car is LispCons pair && pair.Car is int code && code == -1 && pair.Cdr is LispEntityName ename)
                {
                    return FindItem(document, state.Resolve(ename.Handle, document));
                }
            }

            return null;
        }

        // The kinds after R12 measured so; a symbol table record or an object, which entmod takes too, is none of them.
        private static bool NeedsEntityMarker(string type) =>
            type
                is "LWPOLYLINE"
                    or "MTEXT"
                    or "SPLINE"
                    or "ELLIPSE"
                    or "XLINE"
                    or "RAY"
                    or "MLINE"
                    or "HATCH"
                    or "WIPEOUT"
                    or "LEADER"
                    or "REGION"
                    or "3DSOLID"
                    or "BODY"
                    or "MULTILEADER"
                    or "ACAD_TABLE"
                    or "TOLERANCE"
                    or "IMAGE"
                    or "HELIX"
                    or "MESH"
                    or "LIGHT"
                    or "PLANESURFACE";

        // Whether AutoCAD 2021 answers nil to a list for its subclass markers (console, 2026-12-25). A VIEWPORT is not changed
        // by any list. Of an entity with a body of its own, and of a block's attribute and its definition, the marker
        // (100 . "AcDbEntity") alone is no list of the entity. With no marker an entity with a body of its own takes the groups
        // every entity has and xdata, not a transparency (440) nor any other group; a DIMENSION takes none of 41, 42, 44, 45,
        // 71, 72 and 280, and none with a marker given twice. With no marker an entity of a kind that came after R12 takes no
        // xdata beside groups of its own, and one of the older kinds no plot style (390) (console, 2026-12-25). With markers, a
        // SPLINE, LWPOLYLINE, MTEXT, ELLIPSE, RAY, XLINE or ATTDEF takes none of them twice, and no xdata where fewer than two
        // different ones are given (console, 2026-12-26).
        private static bool RefusedByMarkers(string type, List<KeyValuePair<int, object>> given)
        {
            if (type == "VIEWPORT")
            {
                return true;
            }

            bool body = HasBodyOfItsOwn(type);

            if (given.Exists(p => p.Key == 100))
            {
                if (type == "DIMENSION" && HasRepeatedMarker(given))
                {
                    return true;
                }

                if (TakesMarkersOnce(type) && RefusedByMarkersGiven(given))
                {
                    return true;
                }

                return (body || type is "ATTRIB" or "ATTDEF")
                    && given.TrueForAll(p =>
                        p.Key != 100
                        || string.Equals(p.Value as string, "AcDbEntity", StringComparison.OrdinalIgnoreCase)
                    );
            }

            if (body)
            {
                return !given.TrueForAll(p =>
                    p.Key != 440 && (p.Key == -3 || IsCommonGroup(p.Key) || IsOfEveryEntity(p.Key))
                );
            }

            if (NeedsEntityMarker(type))
            {
                return given.Exists(p => p.Key == -3)
                    && !given.TrueForAll(p => p.Key == -3 || IsCommonGroup(p.Key) || IsOfEveryEntity(p.Key));
            }

            return given.Exists(p => p.Key == 390)
                || (type == "DIMENSION" && given.Exists(p => p.Key is 41 or 42 or 44 or 45 or 71 or 72 or 280));
        }

        private static bool TakesMarkersOnce(string type) =>
            type is "SPLINE" or "LWPOLYLINE" or "MTEXT" or "ELLIPSE" or "RAY" or "XLINE" or "ATTDEF";

        // A marker given twice, or xdata beside fewer than two different markers. The lines of a multiline attribute, from
        // 101 on, have markers of their own.
        private static bool RefusedByMarkersGiven(List<KeyValuePair<int, object>> given)
        {
            int lines = given.FindIndex(p => p.Key == 101);
            List<KeyValuePair<int, object>> own = lines < 0 ? given : given.GetRange(0, lines);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool twice = own.Exists(p => p.Key == 100 && p.Value is string marker && !seen.Add(marker));
            return twice || (seen.Count < 2 && given.Exists(p => p.Key == -3));
        }

        private static bool HasRepeatedMarker(List<KeyValuePair<int, object>> given)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            return given.Exists(p => p.Key == 100 && p.Value is string marker && !seen.Add(marker));
        }

        /// <summary>The obliquing angle (51) of a TEXT brought into one turn: 90 radians is 2.03541, -1 is 5.28319 (AutoCAD 2021).</summary>
        private static void TurnObliquing(string type, List<KeyValuePair<int, object>> groups)
        {
            int at = type == "TEXT" ? groups.FindLastIndex(p => p.Key == 51) : -1;

            if (at < 0 || !TryReal(groups[at].Value, out double angle))
            {
                return;
            }

            angle %= 2.0 * Math.PI;
            groups[at] = LispEntityData.Pair(51, angle < 0.0 ? angle + 2.0 * Math.PI : angle);
        }

        private static bool HasBodyOfItsOwn(string type) =>
            type is "MLINE" or "HATCH" or "REGION" or "BODY" or "MESH" or "LIGHT" or "ACAD_TABLE";

        // The groups of AcDbEntity beside the common ones: elevation, thickness, paper space, shadow mode, plot style and layout.
        private static bool IsOfEveryEntity(int code) => code is 38 or 39 or 67 or 284 or 380 or 390 or 410;

        // The name, type and handle of a list and the properties every entity has: no 100 among them.
        private static bool IsCommonGroup(int code) =>
            code is -1 or 0 or 5 or 6 or 8 or 48 or 60 or 62 or 370 or 420 or 430 or 440;

        /// <summary>Whether any group 0 in <paramref name="given"/> matches <paramref name="itemType"/> (or none is given).</summary>
        private static bool MatchesItemType(List<KeyValuePair<int, object>> given, string itemType)
        {
            int typePair = given.FindIndex(p => p.Key == 0);
            return typePair < 0
                || (
                    given[typePair].Value is string type
                    && string.Equals(type, itemType, StringComparison.OrdinalIgnoreCase)
                );
        }

        /// <summary>Whether the last group 66 (attributes-follow flag) in <paramref name="groups"/> is a non-zero integer.</summary>
        private static bool HasAttributesFlag(List<KeyValuePair<int, object>> groups) =>
            LastOf(groups, 66) is int attributes && attributes != 0;

        /// <summary>Collapses duplicate occurrences of <paramref name="code"/> in <paramref name="groups"/> to the last one.</summary>
        private static void KeepLastGroup(List<KeyValuePair<int, object>> groups, int code)
        {
            int last = groups.FindLastIndex(p => p.Key == code);

            if (last < 0)
            {
                return;
            }

            KeyValuePair<int, object> kept = groups[last];
            groups.RemoveAll(p => p.Key == code);
            groups.Add(kept);
        }

        /// <summary>Whether every top-level handle group (5, or 105 on DIMSTYLE) in <paramref name="given"/> matches <paramref name="handle"/> (ignoring case).</summary>
        private static bool MatchesItemHandle(List<KeyValuePair<int, object>> given, string itemType, string handle)
        {
            int depth = 0;

            foreach (KeyValuePair<int, object> pair in given)
            {
                if (pair.Key == 102)
                {
                    depth += LispEntityData.IsOpening(pair) ? 1 : -1;
                    continue;
                }

                if (
                    depth == 0
                    && (pair.Key == 5 || (itemType == "DIMSTYLE" && pair.Key == 105))
                    && !(pair.Value is string text && string.Equals(text, handle, StringComparison.OrdinalIgnoreCase))
                )
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// The space <c>entmod</c> moves an entity into when group 67 switches between Model (0) and Paper (1), or null
        /// when the entity stays in its current space (AutoCAD 2021 ignores group 410 and non-0/1 values of group 67).
        /// </summary>
        private static CadSpace TargetSpaceOf(
            CadDocument document,
            string handle,
            List<KeyValuePair<int, object>> given
        )
        {
            int depth = 0;
            int? spaceFlag = null;

            foreach (KeyValuePair<int, object> pair in given)
            {
                if (pair.Key == 102)
                {
                    depth += LispEntityData.IsOpening(pair) ? 1 : -1;
                    continue;
                }

                if (depth == 0 && pair.Key == 67 && pair.Value is int flag)
                {
                    spaceFlag = flag;
                }
            }

            if (spaceFlag != 0 && spaceFlag != 1)
            {
                return null;
            }

            CadSpace current = document.FindSpace(handle);

            if (current == null)
            {
                return null;
            }

            if (spaceFlag == 1 && current.IsModel)
            {
                return document.DefaultPaperSpace();
            }

            if (spaceFlag == 0 && !current.IsModel)
            {
                return document.ModelSpace;
            }

            return null;
        }

        /// <summary>
        /// The space <c>entmake</c> puts a new entity in when its list holds group 410 or 67, or the working space where it holds
        /// neither (AutoCAD 2021, fp3 probes a3 and a4): group 410 names the layout, whatever the case of the name, and
        /// <c>"Model"</c> is model space; a name no layout has is ignored. Without a usable 410, group 67 chooses: 0 is model
        /// space, any other whole number the layout last shown (<see cref="CadDocument.DefaultPaperSpace"/>, the one shown now
        /// on a layout tab). A 410 that is not text is <c>bad DXF group</c>.
        /// </summary>
        private static CadSpace SpaceToMake(CadDocument document, List<KeyValuePair<int, object>> given)
        {
            int depth = 0;
            string layout = null;
            int? flag = null;

            foreach (KeyValuePair<int, object> pair in given)
            {
                if (pair.Key == 102)
                {
                    depth += LispEntityData.IsOpening(pair) ? 1 : -1;
                    continue;
                }

                if (depth != 0)
                {
                    continue;
                }

                if (pair.Key == 410)
                {
                    layout = pair.Value as string ?? throw LispEntityData.BadGroup(LispEntityData.ToItem(pair));
                }
                else if (pair.Key == 67 && pair.Value is int space)
                {
                    flag = space;
                }
            }

            foreach (CadSpace space in document.Spaces)
            {
                if (layout != null && string.Equals(space.Name, layout, StringComparison.OrdinalIgnoreCase))
                {
                    return space;
                }
            }

            if (flag == null)
            {
                return document.WorkingSpace;
            }

            return flag == 0 ? document.ModelSpace : document.DefaultPaperSpace() ?? document.WorkingSpace;
        }

        /// <summary>
        /// Normalizes ELLIPSE end parameter 42 into [41, 41 + 2π] on <c>entmake</c> and <c>entmod</c> as AutoCAD 2021 does
        /// (07-edge-cases.txt [ell-after], probe2.txt [r29-*]): rejects zero-span (|42 - 41| &lt; 1e-6),
        /// shifts 42 &lt; 41 upward by whole multiples of 2π, and clamps 42 &gt; 41 + 2π to 41 + 2π.
        /// </summary>
        private static bool NormalizeEllipseParameters(
            List<KeyValuePair<int, object>> record,
            List<KeyValuePair<int, object>> changes
        )
        {
            if (!Has(changes, 41) && !Has(changes, 42))
            {
                return true;
            }

            const double twoPi = 2.0 * Math.PI;
            const double minSpan = 1e-6;
            double start = RealGroupOf(changes, 41, RealGroupOf(record, 41, 0.0));
            double end = RealGroupOf(changes, 42, RealGroupOf(record, 42, twoPi));

            if (Math.Abs(end - start) < minSpan)
            {
                return false;
            }

            if (end < start)
            {
                double turns = Math.Ceiling((start - end) / twoPi);
                end += turns * twoPi;
            }
            else if (end > start + twoPi)
            {
                end = start + twoPi;
            }

            changes.RemoveAll(p => p.Key == 42);
            changes.Add(LispEntityData.Pair(42, end));
            return true;
        }

        /// <summary>A whole ellipse made with no normal or parameters has them as entget lists one drawn: 210 (0 0 1), 41 0 and 42 a turn (AutoCAD 2021).</summary>
        private static void DefaultEllipse(string type, List<KeyValuePair<int, object>> groups)
        {
            if (type != "ELLIPSE")
            {
                return;
            }

            // Listed in AutoCAD's order: 210, 40, 41, 42.
            var tail = new List<KeyValuePair<int, object>>(4);

            foreach (int code in new[] { 210, 40, 41, 42 })
            {
                int at = groups.FindLastIndex(p => p.Key == code);

                if (at >= 0)
                {
                    tail.Add(groups[at]);
                }
                else if (code != 40)
                {
                    object value = code == 210 ? new[] { 0.0, 0.0, 1.0 } : (object)(code == 41 ? 0.0 : 2.0 * Math.PI);
                    tail.Add(LispEntityData.Pair(code, value));
                }
            }

            groups.RemoveAll(p => p.Key == 210 || (p.Key >= 40 && p.Key <= 42));
            groups.AddRange(tail);
        }

        private static double RealGroupOf(List<KeyValuePair<int, object>> groups, int code, double fallback)
        {
            int at = groups.FindLastIndex(p => p.Key == code);
            return at >= 0 && TryReal(groups[at].Value, out double value) ? value : fallback;
        }

        /// <summary>Rejects negative DXF group codes other than -1 (entity name), -2 (entity reference), -3 (extended data), -4 (operator) and -5 (persistent reactor) with <c>bad DXF group</c>.</summary>
        private static void RejectInvalidNegativeGroups(List<KeyValuePair<int, object>> given)
        {
            foreach (KeyValuePair<int, object> pair in given)
            {
                if (
                    pair.Key < 0
                    && pair.Key != -1
                    && pair.Key != -2
                    && pair.Key != -3
                    && pair.Key != -4
                    && pair.Key != -5
                )
                {
                    throw LispEntityData.BadGroup(LispEntityData.ToItem(pair));
                }
            }
        }

        /// <summary>The groups of a list that change an entity: not its name, type, handle, owner, space, subclass markers or reactors.</summary>
        private static List<KeyValuePair<int, object>> ChangesOf(List<KeyValuePair<int, object>> given)
        {
            var changes = new List<KeyValuePair<int, object>>();
            int depth = 0;

            foreach (KeyValuePair<int, object> pair in given)
            {
                if (pair.Key == 102)
                {
                    depth += LispEntityData.IsOpening(pair) ? 1 : -1;
                    continue;
                }

                // Not nought in a list turned end for end, where a list of reactors closes before it opens.
                if (depth != 0 || pair.Key < 0 || pair.Key == 0 || pair.Key == 5 || pair.Key == 330)
                {
                    continue;
                }

                if (pair.Key == 100 || pair.Key == 67 || pair.Key == 410)
                {
                    continue;
                }

                changes.Add(pair);
            }

            return changes;
        }

        /// <summary>
        /// The groups of a list that change an entity, as <see cref="ChangesOf"/> gives them, with a lineweight that is none of the
        /// standard ones made the default, as AutoCAD stores (370 . 7) of an entity as (370 . -3). A table record keeps its own.
        /// </summary>
        private static List<KeyValuePair<int, object>> EntityChangesOf(List<KeyValuePair<int, object>> given)
        {
            List<KeyValuePair<int, object>> changes = ChangesOf(given);

            for (int i = 0; i < changes.Count; i++)
            {
                if (changes[i].Key == 370 && changes[i].Value is int weight && !IsEntityLineWeight(weight))
                {
                    changes[i] = new KeyValuePair<int, object>(370, -3);
                }
            }

            return changes;
        }

        /// <summary>Whether a DXF group 370 value is a valid lineweight for an entity (the standard hundredths of a millimetre, plus ByLayer -1, ByBlock -2 and Default -3).</summary>
        private static bool IsEntityLineWeight(int weight) =>
            weight != (int)DxfLineWeight.ByDIPs && Enum.IsDefined(typeof(DxfLineWeight), weight);

        /// <summary>
        /// Whether a name can be the name of a layer: reuses <see cref="CadLayerEditor.IsLayerName"/> (rejects commas, control
        /// characters including DEL, and invalid symbol-table characters) with no leading or trailing whitespace. A <c>|</c>,
        /// which the Layer manager refuses, <c>entmake</c> and <c>entmod</c> take, as AutoCAD 2021 does: the layer
        /// <c>x|y</c> is made.
        /// </summary>
        private static bool IsLayerName(string name) =>
            name != null && CadLayerEditor.IsLayerName(name.Replace('|', '_')) && name.Trim().Length == name.Length;

        /// <summary>
        /// Whether the layer and colour a list gives are ones AutoCAD takes: a layer that is in the drawing or has a name a layer can
        /// have, a colour from 0 (ByBlock) to 256 (ByLayer). AutoCAD gives nil for any other, where the drawing would raise an error.
        /// </summary>
        private static bool FitsLook(DxfDatabase database, List<KeyValuePair<int, object>> changes)
        {
            foreach (KeyValuePair<int, object> pair in changes)
            {
                if (
                    pair.Key == 8
                    && !(pair.Value is string layer && (database.LayerTable.Has(layer) || IsLayerName(layer)))
                )
                {
                    return false;
                }

                if (pair.Key == 62 && !(pair.Value is int colour && colour >= 0 && colour <= 256))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>Whether the layer, linetype and text style a list names are in the drawing (a layer that is not is made later, as AutoCAD makes one); false for a linetype or a text style that is not.</summary>
        private static bool Fits(
            CadDocument document,
            string type,
            List<KeyValuePair<int, object>> changes,
            string keeps = null
        )
        {
            DxfDatabase database = document.Database;

            if (!FitsLook(database, changes) || !LispEntityData.CanWrite(type, changes))
            {
                return false;
            }

            foreach (KeyValuePair<int, object> pair in changes)
            {
                string text = pair.Value as string;

                if (
                    pair.Key == 6
                    && !string.Equals(text, "BYLAYER", StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(text, "BYBLOCK", StringComparison.OrdinalIgnoreCase)
                    && !CadLinetypes.CanBeGiven(database, text)
                    // A list written back keeps the linetype the object has.
                    && !string.Equals(text, keeps, StringComparison.OrdinalIgnoreCase)
                )
                {
                    return false;
                }

                if (
                    pair.Key == 7
                    && (type == "TEXT" || type == "MTEXT" || type == "ATTDEF" || type == "ATTRIB")
                    && !string.Equals(text, "Standard", StringComparison.OrdinalIgnoreCase)
                    && !database.TextStyleTable.Has(text)
                )
                {
                    return false;
                }

                if (pair.Key == 2 && type == "INSERT" && (text == null || !database.BlockTable.Has(text)))
                {
                    return false;
                }

                if (
                    pair.Key == 3
                    && IsDimensionType(type)
                    && !string.IsNullOrEmpty(text)
                    && !database.DimStyleTable.Has(text)
                )
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>The codes whose change places a text again: its words or tag, its points, height, width, angles, style and justification.</summary>
        private static readonly int[] PlacingCodes = { 1, 2, 7, 10, 11, 40, 41, 50, 51, 71, 72, 73, 74, 210 };

        /// <summary>
        /// The list of an <c>entmod</c> the way round <c>entget</c> gives it. One turned end for end, as
        /// <c>(reverse (entget e))</c>, has its type (0) right before its name (-1): what stands up to the name is read back to
        /// front, so that a vertex moved in such a list of an LWPOLYLINE stays where it was in the polyline; groups put after the
        /// name stay after. A list with its name merely put last is taken as it stands. AutoCAD 2021 answers nil for a list
        /// turned end for end of an entity with a code repeated.
        /// </summary>
        private static List<KeyValuePair<int, object>> Forwards(List<KeyValuePair<int, object>> given)
        {
            int kind = given.FindIndex(p => p.Key == 0);
            int name = given.FindIndex(p => p.Key == -1);

            if (kind < 0 || name != kind + 1)
            {
                return given;
            }

            var forwards = new List<KeyValuePair<int, object>>(given);
            forwards.Reverse(0, name + 1);
            return forwards;
        }

        /// <summary>Takes out of an MTEXT's groups what it embeds (101 on), whose codes would be read as the MTEXT's own.</summary>
        private static void LeaveOutEmbedded(string type, List<KeyValuePair<int, object>> groups)
        {
            int at = type == "MTEXT" ? groups.FindIndex(p => p.Key == 101) : -1;

            if (at >= 0)
            {
                groups.RemoveRange(at, groups.Count - at);
            }
        }

        /// <summary>
        /// Where the current annotation scale of a text is its default one, whose place <c>entget</c> lists and the record
        /// holds, gives that scale's context the points, justification and turn of the list <c>entmod</c> was given, as
        /// AutoCAD 2021 does: a text set to Fit between (0, 0) and (300, 0) at 1:10 is drawn and fitted there, its other
        /// scales staying.
        /// </summary>
        private static void PlaceDefaultContext(
            CadDocument document,
            DxfDBText text,
            List<KeyValuePair<int, string>> written
        )
        {
            if (
                !(
                    CadCommands.CurrentContext(document, text) is CadCommands.AnnotationScaleContextInfo current
                    && current.IsDefault
                )
            )
            {
                return;
            }

            string Held(int code) => written.LastOrDefault(p => p.Key == code).Value ?? "0";
            CadCommands.WriteContextValues(
                current.Item,
                "AcDbAnnotScaleObjectContextData",
                new Dictionary<int, string>
                {
                    [70] = Held(72),
                    [50] = Held(50),
                    [10] = Held(10),
                    [20] = Held(20),
                    [11] = Held(11),
                    [21] = Held(21),
                }
            );
        }

        /// <summary>
        /// Works out where the words of a text that is not left on its baseline start (its group 10) from the point it is held by
        /// (group 11), as AutoCAD does when an entity list gives a text a new alignment: the first point is the held point moved
        /// back by the width of the words for the centre (half) and the right (all) and the middle, and down by the height for
        /// the top (all of it), the middle (half of it) and the bottom (the depth of the ink below the baseline). A text held by
        /// both ends (aligned, fitted) keeps its first point and is fitted and turned anew
        /// (<see cref="CadCommands.RefitSpanned"/>). A text 2.5 high held at (50, 0) by its middle and left has its
        /// first point at (50, -1.25); the width comes from the drawing's fonts, and where they do not measure the words from
        /// the picture they are drawn as, as the TEXT command places them: nought where nothing is drawn.
        /// Where the fonts of the drawing, and the Fonts folder of Windows, do measure them, the text is placed by the DXF layer's
        /// own realignment, the routine the object functions' setters run too (<c>vla-put-TextString</c>, <c>vla-put-Alignment</c>),
        /// so that both give the same shift (AutoCAD 2021, feed undo: two centred texts "ab" changed to "a much longer text" move
        /// back by the same 21.4583 whether the object or <c>entmod</c> changed them).
        /// </summary>
        internal static void AlignText(CadDocument document, DxfDBText text)
        {
            int across = (int)text.HorizontalMode;
            int up = (int)text.VerticalMode;

            if (across == 0 && up == 0)
            {
                return;
            }

            // Whatever its vertical mode says, AutoCAD fits it (measured: 73 of 2 as 73 of 0).
            if (across == 3 || across == 5)
            {
                CadCommands.RefitSpanned(document, text);
                return;
            }

            // AutoCAD places a mirrored text as one written forwards and upright, then mirrors the first point about the
            // second along the text's own axes; the fonts measure no mirrored text. The middle (72 of 4) takes no vertical mode.
            bool backwards = text.IsMirroredInX;
            bool upsideDown = text.IsMirroredInY;
            DxfTextVerticalMode vertical = text.VerticalMode;
            text.IsMirroredInX = false;
            text.IsMirroredInY = false;

            if (across == 4)
            {
                text.VerticalMode = DxfTextVerticalMode.TextBase;
                up = 0;
            }

            try
            {
                PlaceForwards(document, text, across, up);
            }
            finally
            {
                text.VerticalMode = vertical;
                text.IsMirroredInX = backwards;
                text.IsMirroredInY = upsideDown;
            }

            if (backwards || upsideDown)
            {
                double turn = text.Rotation;
                GeoVector3 about = InPlane(text, text.AlignmentPoint);
                GeoVector3 placed = InPlane(text, text.Position);
                double x = ((placed.X - about.X) * Math.Cos(turn)) + ((placed.Y - about.Y) * Math.Sin(turn));
                double y = ((placed.Y - about.Y) * Math.Cos(turn)) - ((placed.X - about.X) * Math.Sin(turn));
                x = backwards ? -x : x;
                y = upsideDown ? -y : y;
                text.Position = InWorld(
                    text,
                    about.X + (x * Math.Cos(turn)) - (y * Math.Sin(turn)),
                    about.Y + (x * Math.Sin(turn)) + (y * Math.Cos(turn)),
                    placed.Z
                );
            }
        }

        // A point of a text in the axes of its plane, whose turn is measured there, and back.
        private static GeoVector3 InPlane(DxfDBText text, GeoPoint3 point) =>
            new DxfOcsTransform.Axes(text.Normal).FromWorld(new GeoVector3(point.X, point.Y, point.Z));

        private static GeoPoint3 InWorld(DxfDBText text, double x, double y, double z)
        {
            GeoVector3 world = new DxfOcsTransform.Axes(text.Normal).ToWorld(new GeoVector3(x, y, z));
            return new GeoPoint3(world.X, world.Y, world.Z);
        }

        // The first point of a justified text written forwards and upright, from its second.
        private static void PlaceForwards(CadDocument document, DxfDBText text, int across, int up)
        {
            using (new LispActiveX.MeasuringScope(document))
            {
                if (text.IsMeasured)
                {
                    CadCommands.Realign(document, text);

                    return;
                }
            }

            // A font not found: the words are placed as they are drawn, the way the TEXT command places them.
            if (CadCommands.TryMeasuredStart(document, text, out GeoPoint3 start))
            {
                text.Position = start;
                return;
            }

            double height = text.Height;
            double width = 0.0;
            double depth = 0.0;

            if (
                (across == 1 || across == 2 || across == 4)
                && CadDimensionWords.TryMeasure(
                    text.TextStyle,
                    text.TextString,
                    height,
                    out double measured,
                    out _,
                    out double below
                )
            )
            {
                width = measured * text.WidthFactor;
                depth = below;
            }

            double along =
                across == 1 || across == 4 ? -width / 2.0
                : across == 2 ? -width
                : 0.0;
            double aside =
                across == 4 ? -height / 2.0
                : up == 1 ? depth
                : up == 2 ? -height / 2.0
                : up == 3 ? -height
                : 0.0;
            double cos = Math.Cos(text.Rotation);
            double sin = Math.Sin(text.Rotation);
            GeoVector3 held = InPlane(text, text.AlignmentPoint);
            text.Position = InWorld(
                text,
                held.X + along * cos - aside * sin,
                held.Y + along * sin + aside * cos,
                InPlane(text, text.Position).Z
            );
        }

        /// <summary>Makes a layer that is not in the drawing, as AutoCAD does where a list names one: colour 7, linetype Continuous.</summary>
        private static void EnsureLayer(CadDocument document, string name)
        {
            DxfDatabase database = document.Database;

            if (!database.LayerTable.Has(name))
            {
                var layer = new DxfLayerTableRecord { Name = name, ColorIndex = 7 };

                // The library adds a name with | to a record of an external reference alone; AutoCAD 2021's entmod makes a
                // layer of one with group 70 0, so the flag is taken off once it is in.
                bool barred = name.IndexOf('|') >= 0;

                if (barred)
                {
                    layer.SetDependent(true, false);
                }

                database.LayerTable.Add(layer);

                if (barred)
                {
                    database.File.SetCommon(layer.Item, 70, "0");
                }
            }
        }

        #endregion

        #region entmake

        private static readonly string[] Makeable =
        {
            "LINE",
            "POINT",
            "CIRCLE",
            "ARC",
            "ELLIPSE",
            "TEXT",
            "MTEXT",
            "LWPOLYLINE",
            "SOLID",
            "TRACE",
            "3DFACE",
            "RAY",
            "XLINE",
            "SPLINE",
            "INSERT",
            "ATTDEF",
            "HATCH",
            "LEADER",
            "DIMENSION",
            "ARC_DIMENSION",
            "LARGE_RADIAL_DIMENSION",
        };

        // The columns, rows and spacings only a MINSERT has.
        private static readonly int[] MInsertCodes = { 70, 71, 44, 45 };

        /// <summary>Whether a group is a negative number of vertices (90) of an LWPOLYLINE.</summary>
        private static bool IsNegativeVertexCount(KeyValuePair<int, object> pair) =>
            pair.Key == 90 && pair.Value is int count && count < 0;

        /// <summary>
        /// Of the group 70 <c>entmod</c> is given for a dimension AutoCAD 2021 keeps whether the words were put by hand (128)
        /// and which axis an ordinate measures (64): the type stays what it was, and the picture drawn is the dimension's own
        /// (32), without which a move leaves it behind.
        /// </summary>
        private static void KeepDimensionKind(
            DxfDimension dimension,
            List<KeyValuePair<int, object>> before,
            List<KeyValuePair<int, object>> record
        )
        {
            int at = record.FindIndex(p => p.Key == 70);
            int wasAt = before.FindIndex(p => p.Key == 70);

            if (at < 0 || wasAt < 0 || !(record[at].Value is int given) || !(before[wasAt].Value is int was))
            {
                return;
            }

            int kept = dimension is DxfOrdinateDimension ? 128 | 64 : 128;
            int own = dimension?.DimBlock?.IsAnonymous == true ? 32 : was & 32;
            record[at] = new KeyValuePair<int, object>(70, (was & 15) | (given & kept) | own);
        }

        /// <summary>Whether a type is one of the three records a dimension is, the arc length and jogged radius ones their own.</summary>
        private static bool IsDimensionType(string type) =>
            type == "DIMENSION" || type == "ARC_DIMENSION" || type == "LARGE_RADIAL_DIMENSION";

        /// <summary>The groups an entity cannot be made without.</summary>
        private static int[] RequiredOf(string type)
        {
            switch (type)
            {
                case "LINE":
                case "RAY":
                case "XLINE":
                    return new[] { 10, 11 };
                case "POINT":
                case "LEADER":
                    return new[] { 10 };
                case "CIRCLE":
                    return new[] { 10, 40 };
                case "ARC":
                    return new[] { 10, 40, 50, 51 };
                case "ELLIPSE":
                    return new[] { 10, 11, 40 };
                case "TEXT":
                    return new[] { 10, 40, 1 };
                case "MTEXT":
                    return new[] { 10, 1 };
                case "LWPOLYLINE":
                    return new[] { 10 };
                case "SOLID":
                case "TRACE":
                case "3DFACE":
                    return new[] { 10, 11, 12, 13 };
                case "HATCH":
                    return new[] { 10, 210, 2, 70, 71, 91, 75, 76, 98 };
                case "INSERT":
                    return new[] { 2, 10 };
                case "ATTDEF":
                case "ATTRIB":
                    return new[] { 10, 40, 1, 2 };
                default:
                    return new int[0];
            }
        }

        /// <summary>
        /// Checks that R13+ entity types carry AutoCAD's required <c>100</c> subclass markers in order and exact case, and
        /// that a <c>DIMENSION</c> which supplies any <c>100</c> marker includes its base and subtype markers.
        /// </summary>
        private static bool HasRequiredMarkers(string type, List<KeyValuePair<int, object>> given)
        {
            var markers = new List<string>();
            int depth = 0;

            foreach (KeyValuePair<int, object> pair in given)
            {
                if (pair.Key == 102)
                {
                    depth += LispEntityData.IsOpening(pair) ? 1 : -1;
                    continue;
                }

                if (depth == 0 && pair.Key == 100 && pair.Value is string marker)
                {
                    markers.Add(marker);
                }
            }

            if (IsDimensionType(type))
            {
                if (markers.Count == 0)
                {
                    return type == "DIMENSION";
                }

                int kind = (LastOf(given, 70) is int flags ? flags : 0) & 15;
                string[] needed =
                    type == "ARC_DIMENSION" ? new[] { "AcDbEntity", "AcDbDimension", "AcDbArcDimension" }
                    : type == "LARGE_RADIAL_DIMENSION"
                        ? new[] { "AcDbEntity", "AcDbDimension", "AcDbRadialDimensionLarge" }
                    : DimensionMarkersOf(kind);
                return needed != null && HasMarkersInOrder(markers, needed);
            }

            string subclass = RequiredSubclassOf(type);
            return subclass == null || HasMarkersInOrder(markers, new[] { "AcDbEntity", subclass });
        }

        private static string RequiredSubclassOf(string type)
        {
            switch (type)
            {
                case "MTEXT":
                    return "AcDbMText";
                case "LWPOLYLINE":
                    return "AcDbPolyline";
                case "ELLIPSE":
                    return "AcDbEllipse";
                case "SPLINE":
                    return "AcDbSpline";
                case "RAY":
                    return "AcDbRay";
                case "XLINE":
                    return "AcDbXline";
                case "LEADER":
                    return "AcDbLeader";
                case "HATCH":
                    return "AcDbHatch";
                default:
                    return EntityKindOf(type)?.Marker;
            }
        }

        private static string[] DimensionMarkersOf(int kind)
        {
            switch (kind)
            {
                case 0:
                    return new[] { "AcDbEntity", "AcDbDimension", "AcDbAlignedDimension", "AcDbRotatedDimension" };
                case 1:
                    return new[] { "AcDbEntity", "AcDbDimension", "AcDbAlignedDimension" };
                case 2:
                    return new[] { "AcDbEntity", "AcDbDimension", "AcDb2LineAngularDimension" };
                case 3:
                    return new[] { "AcDbEntity", "AcDbDimension", "AcDbDiametricDimension" };
                case 4:
                    return new[] { "AcDbEntity", "AcDbDimension", "AcDbRadialDimension" };
                case 5:
                    return new[] { "AcDbEntity", "AcDbDimension", "AcDb3PointAngularDimension" };
                case 6:
                    return new[] { "AcDbEntity", "AcDbDimension", "AcDbOrdinateDimension" };
                default:
                    return null;
            }
        }

        private static bool HasMarkersInOrder(List<string> present, string[] required)
        {
            int index = 0;

            foreach (string marker in present)
            {
                if (string.Equals(marker, required[index], StringComparison.Ordinal))
                {
                    index++;

                    if (index == required.Length)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        // What entmake makes of a SPLINE has its planar flag settled as it is made (CadSplines).
        private static Placement SettlingSplines(Placement made) =>
            made == null
                ? (Placement)null
                : (s, block, extra) =>
                {
                    DxfEntity entity = made(s, block, extra);

                    if (entity is DxfSpline)
                    {
                        CadSplines.Settle(entity.Item);
                    }

                    return entity;
                };

        /// <summary>
        /// Makes an entity of a list of groups in the current space, as <c>entmake</c> does: the entity is made as the record of
        /// a small DXF and brought into the drawing as a paste does, so that the drawing's layers, linetypes and styles are the
        /// ones it uses (a layer that is not there is made, colour 7); the groups -1, 5 and 330 are ignored. Gives the list, or
        /// nil where the type cannot be made or a group it needs is missing. A POLYLINE, a block reference with attributes and a
        /// BLOCK are made from several calls, and the records of the tables from one (<see cref="TryMakeSpecial"/>); while a BLOCK
        /// is pending the entities made go into its definition, not into the space.
        /// </summary>
        private static object EntMake(LispInterpreter lisp, CadCommandSession session, object list) =>
            EntMake(lisp, session, list, out _);

        private static object EntMake(
            LispInterpreter lisp,
            CadCommandSession session,
            object list,
            out string madeHandle
        )
        {
            madeHandle = null;
            EnsureEntityList(list);

            // A dictionary, an XRECORD and the other objects of MadeObjects are no entities: they are made with no owner.
            if (TryMakeObject(session, list, false, out object madeObject))
            {
                return madeObject;
            }

            if (!LispEntityData.ReadEntityList(list, out List<KeyValuePair<int, object>> given))
            {
                return null;
            }

            if (given.Exists(p => p.Key == 999))
            {
                return null;
            }

            // The name of an entity may come first, as it does in the list entget gives (runs/hhh makes a copy of one from its list).
            int typeAt = given.FindIndex(p => p.Key != -1);

            if (!(typeAt >= 0 && given[typeAt].Key == 0 && given[typeAt].Value is string typed))
            {
                return null;
            }

            string type = typed.ToUpperInvariant();

            if (TryMakeSpecial(lisp, session, type, given, list, out object special, out madeHandle))
            {
                if (special == null && type != "BLOCK" && type != "ENDBLK")
                {
                    PendingOf(session.Document).Block = null;
                }

                return special;
            }

            // An entity that cannot be made while a BLOCK is pending drops the block (AutoCAD 2021, l2p pa: ENDBLK then gives nil).
            object made = MakeEntity(lisp, session, type, given, list, out madeHandle);

            if (made == null)
            {
                PendingOf(session.Document).Block = null;
            }

            return made;
        }

        // AutoCAD 2021 makes words of no height, or of one below nought, TEXTSIZE high; entmod keeps what it is given.
        private static void DefaultTextHeight(DxfDatabase database, string type, List<KeyValuePair<int, object>> groups)
        {
            if (type != "TEXT" && type != "MTEXT" && type != "ATTDEF" && type != "ATTRIB")
            {
                return;
            }

            int at = groups.FindIndex(p => p.Key == 40);

            if (
                at >= 0
                && (groups[at].Value is double real ? real <= 0.0 : groups[at].Value is int whole && whole <= 0)
            )
            {
                double size = database.Textsize > 0.0 ? database.Textsize : 2.5;
                groups[at] = new KeyValuePair<int, object>(40, size);
            }
        }

        /// <summary>One entity of a list, made in the current space or kept for the block that is pending; nil where it cannot be made.</summary>
        private static object MakeEntity(
            LispInterpreter lisp,
            CadCommandSession session,
            string type,
            List<KeyValuePair<int, object>> given,
            object list,
            out string madeHandle
        )
        {
            madeHandle = null;
            EntityKind asGroups = EntityKindOf(type);

            if (asGroups == null && Array.IndexOf(Makeable, type) < 0)
            {
                return null;
            }

            RejectInvalidNegativeGroups(given);
            CadSpace target = SpaceToMake(session.Document, given);

            if (!HasRequiredMarkers(type, given))
            {
                return null;
            }

            // The extended data of a group -3 is checked first: an entity whose application is not registered is not made.
            if (!TryXdata(lisp, session.Document, given, out XdataChange xdata))
            {
                return null;
            }

            if (xdata != null && XdataExceedsLimit(lisp, xdata.Written))
            {
                return null;
            }

            // A kind made of its groups keeps them as they are; only its head (layer, colour, linetype ...) is settled as any is.
            List<KeyValuePair<int, object>> body =
                asGroups == null ? null : KindBody(session.Document, asGroups, given);

            if (asGroups != null && body == null)
            {
                return null;
            }

            // The lines of an ATTDEF of several lines are put into its record when it is made.
            var listed = new List<KeyValuePair<int, object>>(given);
            List<KeyValuePair<int, object>> lines = TakeLines(type, listed);
            List<KeyValuePair<int, object>> groups = EntityChangesOf(listed);

            if (lines != null && !HasLineMarkers(type, given))
            {
                return null;
            }

            if (asGroups != null)
            {
                CompletePoints(type, body);
                groups.RemoveAll(p => !LispEntityData.IsHeadCode(p.Key));
            }

            CompletePoints(type, groups);
            LeaveOutEmbedded(type, groups);
            LispEntityData.TurnMText(type, new List<KeyValuePair<int, object>>(), groups);

            // AutoCAD 2021 gives an MTEXT of a normal and of neither 11 nor 50 the world x axis, whatever the normal: without
            // it the drawing would take the x axis of the normal's own system.
            if (type == "MTEXT" && groups.Exists(p => p.Key == 210) && !groups.Exists(p => p.Key == 11 || p.Key == 50))
            {
                groups.Add(new KeyValuePair<int, object>(11, new[] { 1.0, 0.0, 0.0 }));
            }

            TakeLinetypeAndColour(session.Document.Database, groups);

            DefaultRadius(lisp, type, groups);
            DefaultEllipse(type, groups);
            TurnObliquing(type, groups);
            DefaultTextHeight(session.Document.Database, type, groups);
            DefaultInsertScales(lisp, type, groups);
            List<KeyValuePair<int, string>> lineGroups =
                lines == null ? null : LineGroups(session.Document, type, groups, lines);

            if (lines != null && lineGroups == null)
            {
                return null;
            }

            // A text takes the last justification groups (72, 73), and one left on its baseline has no second point: AutoCAD keeps group 11 at 0,0,0.
            if (type == "TEXT")
            {
                KeepLastGroup(groups, 72);
                KeepLastGroup(groups, 73);

                if (
                    !(LastOf(groups, 72) is int hJust && hJust != 0) && !(LastOf(groups, 73) is int vJust && vJust != 0)
                )
                {
                    groups.RemoveAll(p => p.Key == 11);
                }
            }

            if (type == "LWPOLYLINE" && given.Exists(IsNegativeVertexCount))
            {
                return null;
            }

            foreach (int required in RequiredOf(type))
            {
                if (!groups.Exists(p => p.Key == required))
                {
                    return null;
                }
            }

            if (type == "HATCH" && !HasValidHatchPattern(groups))
            {
                return null;
            }

            if (type == "SPLINE")
            {
                // Two fit points or more make the spline whatever control points and knots come with them (AutoCAD 2021, psp2).
                if (groups.FindAll(p => p.Key == 11).Count < 2)
                {
                    if (!groups.Exists(p => p.Key == 10) || !groups.Exists(p => p.Key == 40))
                    {
                        return null;
                    }
                }
            }

            if (IsDimensionType(type))
            {
                int kind = (LastOf(groups, 70) is int flags ? flags : 0) & 15;

                if (type == "DIMENSION" && (kind < 0 || kind > 6))
                {
                    return null;
                }

                // Of the 70 given for a jogged radius AutoCAD 2021 keeps the bit of words put by hand (128): its type is 9.
                if (type == "LARGE_RADIAL_DIMENSION")
                {
                    int put = LastOf(groups, 70) is int given70 ? given70 & 128 : 0;
                    int at = groups.FindIndex(p => p.Key == 70);
                    groups.RemoveAll(p => p.Key == 70);
                    groups.Insert(Math.Max(at, 0), new KeyValuePair<int, object>(70, put | 9));
                }

                string currentDimStyle = string.IsNullOrEmpty(session.Document.Database.Dimstyle)
                    ? "Standard"
                    : session.Document.Database.Dimstyle;

                if (!groups.Exists(p => p.Key == 3))
                {
                    groups.Add(new KeyValuePair<int, object>(3, currentDimStyle));
                }

                // Anonymous *D picture blocks from entget lists are regenerated for the new dimension.
                groups.RemoveAll(p =>
                    p.Key == 2
                    && p.Value is string blockName
                    && blockName.StartsWith("*D", StringComparison.OrdinalIgnoreCase)
                );
            }

            if (type == "LEADER")
            {
                string currentDimStyle = string.IsNullOrEmpty(session.Document.Database.Dimstyle)
                    ? "Standard"
                    : session.Document.Database.Dimstyle;
                int styleAt = groups.FindLastIndex(p => p.Key == 3);

                if (
                    styleAt < 0
                    || !(groups[styleAt].Value is string styleName)
                    || !session.Document.Database.DimStyleTable.Has(styleName)
                )
                {
                    groups.RemoveAll(p => p.Key == 3);
                    groups.Add(new KeyValuePair<int, object>(3, currentDimStyle));
                }
            }

            // AutoCAD 2021 keeps the start of an ellipse's arc as given, 90 radians as 90, and brings the end to within one turn
            // above it, as entmod does; an arc of no sweep it does not make.
            if (type == "ELLIPSE" && !NormalizeEllipseParameters(new List<KeyValuePair<int, object>>(), groups))
            {
                return null;
            }

            CadDocument document = session.Document;
            int layerAt = groups.FindLastIndex(p => p.Key == 8);
            string layer = layerAt >= 0 ? (string)groups[layerAt].Value : document.Database.Clayer;

            if (!Fits(document, type, groups))
            {
                return null;
            }

            groups.RemoveAll(p => p.Key == 8);
            Func<Placement> prepare = () =>
                OnBarredLayer(
                    asGroups != null
                        ? PrepareKind(session, asGroups, layer, groups, body)
                        : WithLines(Place(session, type, layer, groups), lineGroups),
                    layer
                );
            PendingBlock block = PendingOf(document).Block;

            // An entity made while a BLOCK is pending is kept for its definition.
            if (block != null)
            {
                Placement kept = SettlingSplines(prepare());

                if (kept == null)
                {
                    return null;
                }

                // The extended data goes in with the entity, when ENDBLK makes the definition (AutoCAD 2021, review V6 probe p3).
                block.Entries.Add(
                    xdata == null
                        ? kept
                        : (s, definition, into) =>
                        {
                            DxfEntity made = kept(s, definition, into);

                            if (made != null)
                            {
                                WriteXdata(made.Item.File, made.Item, xdata);
                            }

                            return made;
                        }
                );
                return list;
            }

            CadSpace space = target;
            session.OpenLispStep();
            Placement place = SettlingSplines(prepare());

            if (place == null || !Put(session, space, place, out DxfEntity created))
            {
                return null;
            }

            madeHandle = created.Handle;

            if (xdata != null)
            {
                WriteMadeXdata(session, madeHandle, xdata);
            }

            return list;
        }

        /// <summary>Gives the entity just made the extended data of its list, in the step of the evaluation.</summary>
        private static void WriteMadeXdata(CadCommandSession session, string handle, XdataChange xdata)
        {
            if (string.IsNullOrEmpty(handle))
            {
                return;
            }

            session.Apply("ENTMAKE", null, s =>
            {
                DxfEntity entity = s.Document.FindEntity(handle);

                if (entity != null)
                {
                    WriteXdata(entity.Item.File, entity.Item, xdata);
                }
            });
        }

        /// <summary>
        /// Checks that a <c>HATCH</c> carries valid <c>AcDbHatch</c> groups after <c>76</c>: no group <c>47</c> before
        /// <c>98</c> (on solid or pattern hatches), and for pattern hatches (<c>70 = 0</c>), <c>52, 41, 77, 78</c> in that
        /// exact order after <c>76</c> followed by <c>78</c> complete pattern lines (<c>53, 43, 44, 45, 46, 79</c> plus
        /// <c>79</c> dash lengths <c>49</c>) directly before <c>98</c>. Common <c>AcDbEntity</c> head groups (such as
        /// <c>8</c> or <c>62</c>) are ignored here because <see cref="Fragment"/> moves them to <c>AcDbEntity</c>.
        /// </summary>
        private static bool HasValidHatchPattern(List<KeyValuePair<int, object>> groups)
        {
            List<KeyValuePair<int, object>> body = groups.FindAll(p => !LispEntityData.IsHeadCode(p.Key));
            int solidAt = body.FindIndex(p => p.Key == 70);

            if (solidAt < 0 || !(body[solidAt].Value is int solidFlag))
            {
                return false;
            }

            int idx76 = body.FindIndex(p => p.Key == 76);
            int idx98 = body.FindIndex(p => p.Key == 98);

            if (idx76 < 0 || idx98 <= idx76)
            {
                return false;
            }

            // Before the count of the loops (91) there is one point, the elevation: a list sorted by code has the loops' points
            // there too, and AutoCAD 2021 makes nothing of it.
            int loops = body.FindIndex(p => p.Key == 91);

            if (loops >= 0 && body.FindAll(p => p.Key == 10).Count > body.Skip(loops).Count(p => p.Key == 10) + 1)
            {
                return false;
            }

            // AutoCAD 2021 refuses group 47 (pixel size) before group 98 on both pattern and solid hatches.
            for (int i = 0; i < idx98; i++)
            {
                if (body[i].Key == 47)
                {
                    return false;
                }
            }

            if (solidFlag != 0)
            {
                return true;
            }

            if (
                idx76 + 4 >= idx98
                || body[idx76 + 1].Key != 52
                || body[idx76 + 2].Key != 41
                || body[idx76 + 3].Key != 77
                || body[idx76 + 4].Key != 78
                || !(body[idx76 + 4].Value is int lineCount)
                || lineCount < 0
            )
            {
                return false;
            }

            int cursor = idx76 + 5;

            for (int line = 0; line < lineCount; line++)
            {
                if (
                    cursor + 5 >= idx98
                    || body[cursor].Key != 53
                    || body[cursor + 1].Key != 43
                    || body[cursor + 2].Key != 44
                    || body[cursor + 3].Key != 45
                    || body[cursor + 4].Key != 46
                    || body[cursor + 5].Key != 79
                    || !(body[cursor + 5].Value is int dashCount)
                    || dashCount < 0
                )
                {
                    return false;
                }

                cursor += 6;

                for (int dash = 0; dash < dashCount; dash++)
                {
                    if (cursor >= idx98 || body[cursor].Key != 49)
                    {
                        return false;
                    }

                    cursor++;
                }
            }

            return cursor == idx98;
        }

        /// <summary>
        /// How an entity that has been checked is put where it goes: into a block (and into a space, where there is one), inside the
        /// edit of a step. Gives the entity it made, null where it made none.
        /// </summary>
        private delegate DxfEntity Placement(CadEditScope scope, DxfBlockTableRecord block, CadSpace space);

        /// <summary>Puts a placement into a space as one step of the evaluation; false where it made nothing or the edit failed.</summary>
        private static bool Put(CadCommandSession session, CadSpace space, Placement place) =>
            Put(session, space, place, out _);

        /// <summary>Puts a placement into a space as one step of the evaluation, returning the created entity.</summary>
        private static bool Put(CadCommandSession session, CadSpace space, Placement place, out DxfEntity created)
        {
            DxfEntity made = null;
            CadEditResult result = session.Apply("ENTMAKE", null, s => made = place(s, space.Block, space));
            created = result.Succeeded ? made : null;
            return created != null;
        }

        /// <summary>The placement of an entity of a type whose groups have been checked; null where its record cannot be made.</summary>
        private static Placement Place(
            CadCommandSession session,
            string type,
            string layer,
            List<KeyValuePair<int, object>> groups
        )
        {
            if (type == "INSERT")
            {
                return PrepareInsert(session, layer, groups, null);
            }

            if (type == "SPLINE" && groups.FindAll(p => p.Key == 11).Count >= 2)
            {
                return PrepareFitSpline(session, layer, groups);
            }

            DxfDatabase fragment;

            try
            {
                fragment = DxfDatabase.Parse(Fragment(type, layer, groups));
            }
            catch (Exception exception) when (!(exception is OutOfMemoryException))
            {
                GeometryHelperLog.Warn("LispDrawing: entmake could not read the entity it was given.", exception);
                return null;
            }

            return PlaceFragment(fragment);
        }

        /// <summary>
        /// A placement that first makes the layer where it is named with a <c>|</c> and not in the drawing: the library takes an
        /// entity on such a layer where the drawing has the record alone.
        /// </summary>
        private static Placement OnBarredLayer(Placement placed, string layer) =>
            placed == null || layer.IndexOf('|') < 0
                ? placed
                : (s, block, space) =>
                {
                    EnsureLayer(s.Document, layer);
                    return placed(s, block, space);
                };

        /// <summary>A placement that puts the lines of an attribute of several lines into the record it makes; the placement itself where there are none.</summary>
        private static Placement WithLines(Placement placed, List<KeyValuePair<int, string>> lines) =>
            placed == null || lines == null
                ? placed
                : (s, block, space) =>
                {
                    DxfEntity made = placed(s, block, space);

                    if (made != null)
                    {
                        WriteLines(made.Item, lines);
                    }

                    return made;
                };

        /// <summary>The placement of the one entity a small DXF holds: brought in as a paste brings it.</summary>
        private static Placement PlaceFragment(DxfDatabase fragment)
        {
            var held = new List<DxfEntity>();

            foreach (DxfEntity made in fragment.ModelSpace)
            {
                held.Add(made);
            }

            if (held.Count != 1)
            {
                return null;
            }

            return (s, block, space) =>
            {
                DxfEntity added = null;

                foreach (DxfEntity copy in fragment.WblockCloneObjects(held, block))
                {
                    if (!string.IsNullOrEmpty(copy.Handle) && !copy.IsErased)
                    {
                        if (space != null)
                        {
                            s.Added(space, copy);
                        }

                        added = copy;

                        if (
                            copy is DxfDBText text
                            && (
                                text.HorizontalMode != DxfTextHorizontalMode.TextLeft
                                || text.VerticalMode != DxfTextVerticalMode.TextBase
                            )
                        )
                        {
                            AlignText(s.Document, text);
                        }
                        else if (copy is DxfDimension dimension && dimension.DimBlock == null)
                        {
                            var picture = new DxfBlockTableRecord { Name = "*D" };
                            s.Database.BlockTable.Add(picture);
                            dimension.DimBlock = picture;

                            if (
                                !CadCommands.Redraw(dimension, s.Database)
                                && dimension is DxfLineAngularDimension2 twoLines
                                && TryCollinearAngularMeasurement(twoLines, out double collinearAngle)
                            )
                            {
                                dimension.WriteMeasurement(collinearAngle);
                            }
                        }
                    }
                }

                return added;
            };
        }

        /// <summary>
        /// Computes group <c>42</c> for a collinear two-line angular dimension (<see cref="DxfLineAngularDimension2"/>)
        /// whose lines do not intersect at a single point: <see cref="Math.PI"/> when the arc point lies off the common
        /// line and <c>0.0</c> when it lies on the line (matching AutoCAD 2021); false for parallel non-collinear or
        /// zero-length lines (where AutoCAD leaves <c>42</c> unset / <c>-1.0</c>).
        /// </summary>
        private static bool TryCollinearAngularMeasurement(DxfLineAngularDimension2 dimension, out double angle)
        {
            angle = 0.0;
            var tolerance = new Tolerance(1E-9, 1E-9);
            var d1 = new GeoVector2(
                dimension.XLine1End.X - dimension.XLine1Start.X,
                dimension.XLine1End.Y - dimension.XLine1Start.Y
            );
            var d2 = new GeoVector2(
                dimension.XLine2End.X - dimension.XLine2Start.X,
                dimension.XLine2End.Y - dimension.XLine2Start.Y
            );

            if (d1.Length <= tolerance.EqualPoint || d2.Length <= tolerance.EqualPoint)
            {
                return false;
            }

            var line1 = new GeoXLine2(new GeoPoint2(dimension.XLine1Start.X, dimension.XLine1Start.Y), d1);
            var line2 = new GeoXLine2(new GeoPoint2(dimension.XLine2Start.X, dimension.XLine2Start.Y), d2);

            if (!line1.IsSameLineAs(line2, tolerance))
            {
                return false;
            }

            var arcPoint = new GeoPoint2(dimension.ArcPoint.X, dimension.ArcPoint.Y);
            angle = line1.DistanceTo(arcPoint, tolerance) <= tolerance.EqualPoint ? 0.0 : Math.PI;
            return true;
        }

        /// <summary>
        /// Gives a circle or an arc whose list has a radius below nought the radius 1 and says so, as AutoCAD 2021 does for
        /// <c>entmake</c> and <c>entmod</c> (console): "Invalid circle radius (-5.0000) defaulted to 1.0000." or the same with
        /// "arc". A radius of nought is kept, with no message.
        /// </summary>
        private static void DefaultRadius(LispInterpreter lisp, string type, List<KeyValuePair<int, object>> groups)
        {
            if (type != "CIRCLE" && type != "ARC")
            {
                return;
            }

            int radiusAt = groups.FindLastIndex(p => p.Key == 40);
            double radius =
                radiusAt < 0 ? 0.0
                : groups[radiusAt].Value is double real ? real
                : groups[radiusAt].Value is int whole ? whole
                : 0.0;

            if (radius < 0.0)
            {
                lisp.Write(
                    "Invalid "
                        + (type == "CIRCLE" ? "circle" : "arc")
                        + " radius ("
                        + radius.ToString("F4", CultureInfo.InvariantCulture)
                        + ") defaulted to 1.0000.\n"
                );
                groups[radiusAt] = new KeyValuePair<int, object>(40, 1.0);
            }
        }

        /// <summary>
        /// Replaces zero block reference scale factors (41, 42, 43) with 1.0 and writes AutoCAD 2021's diagnostic line
        /// (<c>Invalid block reference scale (0.0000) defaulted to 1.0000.</c>).
        /// </summary>
        private static void DefaultInsertScales(
            LispInterpreter lisp,
            string type,
            List<KeyValuePair<int, object>> groups
        )
        {
            if (type != "INSERT")
            {
                return;
            }

            for (int i = 0; i < groups.Count; i++)
            {
                int code = groups[i].Key;

                if (code != 41 && code != 42 && code != 43)
                {
                    continue;
                }

                double scale =
                    groups[i].Value is double real ? real
                    : groups[i].Value is int whole ? whole
                    : 1.0;

                if (Math.Abs(scale) <= Tolerance.Default.EqualPoint)
                {
                    lisp.Write(
                        "Invalid block reference scale ("
                            + scale.ToString("F4", CultureInfo.InvariantCulture)
                            + ") defaulted to 1.0000.\n"
                    );
                    groups[i] = new KeyValuePair<int, object>(code, 1.0);
                }
            }
        }

        /// <summary>
        /// Settles the linetype and colour groups of a list <c>entmake</c> is given as AutoCAD does (feeds ft, dcd and undo): a list
        /// with no group 6 takes the drawing's CELTYPE (<c>(6 . "Continuous")</c> on a blank drawing, nothing where it is ByLayer)
        /// and one with no group 62 its CECOLOR (<c>(62 . 1)</c>, <c>(62 . 0)</c> for ByBlock, nothing for ByLayer; AutoCAD 2021,
        /// console, l2p2 pf and ph: the colour first, then the linetype), and a <c>ByLayer</c> linetype or a colour 256 that is
        /// given is dropped, with CELTYPE or CECOLOR not put in its place: an entity that is ByLayer has no group for it.
        /// </summary>
        private static void TakeLinetypeAndColour(DxfDatabase database, List<KeyValuePair<int, object>> groups)
        {
            int lastLinetype = groups.FindLastIndex(p => p.Key == 6);
            int lastColour = groups.FindLastIndex(p => p.Key == 62);
            int lastTrueColor = groups.FindLastIndex(p => p.Key == 420);
            bool linetypeGiven = lastLinetype >= 0;
            bool colourGiven = lastColour >= 0;
            bool trueColorGiven = lastTrueColor >= 0 && groups[lastTrueColor].Value is int;
            KeyValuePair<int, object>? chosenLinetype = linetypeGiven
                ? groups[lastLinetype]
                : (KeyValuePair<int, object>?)null;
            KeyValuePair<int, object>? chosenColour = colourGiven
                ? groups[lastColour]
                : (KeyValuePair<int, object>?)null;
            int trueColorRgb = trueColorGiven ? (int)groups[lastTrueColor].Value : 0;

            if (linetypeGiven)
            {
                groups.RemoveAll(p => p.Key == 6);

                if (
                    !(
                        chosenLinetype.Value.Value is string name
                        && string.Equals(name, "ByLayer", StringComparison.OrdinalIgnoreCase)
                    )
                )
                {
                    groups.Insert(0, chosenLinetype.Value);
                }
            }

            if (trueColorGiven)
            {
                // AutoCAD 2021 always pairs a true colour (420) with its nearest ACI index (62), overriding any given 62 or CECOLOR.
                groups.RemoveAll(p => p.Key == 62 || p.Key == 420);
                short nearest = DxfColor
                    .FromRgb(
                        (byte)((trueColorRgb >> 16) & 0xFF),
                        (byte)((trueColorRgb >> 8) & 0xFF),
                        (byte)(trueColorRgb & 0xFF)
                    )
                    .ColorIndex;
                groups.Insert(0, new KeyValuePair<int, object>(420, trueColorRgb));
                groups.Insert(0, new KeyValuePair<int, object>(62, (int)nearest));
            }
            else if (colourGiven)
            {
                groups.RemoveAll(p => p.Key == 62);

                if (!(chosenColour.Value.Value is int color && color == 256))
                {
                    groups.Insert(0, chosenColour.Value);
                }
            }

            string celtype = database.Celtype;

            if (
                !linetypeGiven
                && !string.IsNullOrEmpty(celtype)
                && !string.Equals(celtype, "ByLayer", StringComparison.OrdinalIgnoreCase)
                && (
                    string.Equals(celtype, "ByBlock", StringComparison.OrdinalIgnoreCase)
                    || database.LinetypeTable.Has(celtype)
                )
            )
            {
                groups.Insert(0, new KeyValuePair<int, object>(6, celtype));
            }

            DxfColor current = database.CurrentColor;
            short cecolor = current.ColorIndex;

            if (!trueColorGiven && !colourGiven && cecolor >= 0 && cecolor <= 255)
            {
                if (current.IsByColor)
                {
                    groups.Insert(
                        0,
                        new KeyValuePair<int, object>(420, (current.Red << 16) | (current.Green << 8) | current.Blue)
                    );
                }

                groups.Insert(0, new KeyValuePair<int, object>(62, (int)cecolor));
            }
        }

        /// <summary>A point of two coordinates gets the Z of 0 on 3D entities, while LWPOLYLINE code 10 vertices are stripped to 2D (AutoCAD 2021).</summary>
        private static void CompletePoints(string type, List<KeyValuePair<int, object>> groups)
        {
            if (type == "LWPOLYLINE")
            {
                for (int i = 0; i < groups.Count; i++)
                {
                    if (groups[i].Key == 10 && groups[i].Value is double[] vertex && vertex.Length > 2)
                    {
                        groups[i] = new KeyValuePair<int, object>(10, new[] { vertex[0], vertex[1] });
                    }
                }

                return;
            }

            for (int i = 0; i < groups.Count; i++)
            {
                if (groups[i].Value is double[] point && point.Length == 2)
                {
                    groups[i] = new KeyValuePair<int, object>(groups[i].Key, new[] { point[0], point[1], 0.0 });
                }
            }
        }

        /// <summary>The text of a DXF holding one entity, with the groups of a list, for the drawing to take as it takes any entity pasted.</summary>
        private static string Fragment(string type, string layer, List<KeyValuePair<int, object>> groups)
        {
            // The groups of the look (linetype, colour ...) go where AutoCAD writes them, after the layer and before the subclass.
            List<KeyValuePair<int, object>> look = groups.FindAll(p => LispEntityData.IsHeadCode(p.Key));
            var body = groups.FindAll(p => !LispEntityData.IsHeadCode(p.Key));

            List<KeyValuePair<int, object>> placed =
                type == "ATTDEF" ? AttributeMarked(type, body) : LispEntityData.Marked(type, body);
            var text = new StringBuilder();
            WriteGroup(text, 0, type);
            WriteGroup(text, 100, "AcDbEntity");
            WriteGroup(text, 8, layer);

            foreach (KeyValuePair<int, string> group in LispEntityData.ToGroups(type, look))
            {
                WriteGroup(text, group.Key, group.Value);
            }

            foreach (KeyValuePair<int, string> group in LispEntityData.ToGroups(type, placed))
            {
                WriteGroup(text, group.Key, group.Value);
            }

            return Wrap(text.ToString());
        }

        /// <summary>
        /// The fit data a list of a <c>SPLINE</c> gives: its points (group 11), tangents (12 and 13) and fit tolerance (44), of the
        /// <paramref name="degree"/>; null where it has fewer than two points.
        /// </summary>
        private static DxfFitData? FitDataOf(List<KeyValuePair<int, object>> groups, int degree)
        {
            var fitPoints = new List<GeoPoint3>();

            foreach (KeyValuePair<int, object> pair in groups)
            {
                if (pair.Key == 11 && pair.Value is double[] pt && pt.Length >= 2)
                {
                    fitPoints.Add(new GeoPoint3(pt[0], pt[1], pt.Length > 2 ? pt[2] : 0.0));
                }
            }

            if (fitPoints.Count < 2)
            {
                return null;
            }

            double fitTolerance = RealOf(groups, 44, 1E-10);

            // AutoCAD 2021 (accoreconsole, psp2) takes the flags of group 70 for nothing: the spline is a clamped cubic through the
            // points, closed where the last point is the first again (flags 1065, or 1067 with both tangents) and open where not,
            // however bits 1, 2 and 2048 are set, and never periodic.
            GeoVector3 startTangent = new GeoVector3(0.0, 0.0, 0.0);
            GeoVector3 endTangent = new GeoVector3(0.0, 0.0, 0.0);
            bool hasTangents = false;

            if (LastOf(groups, 12) is double[] start && start.Length >= 2)
            {
                startTangent = new GeoVector3(start[0], start[1], start.Length > 2 ? start[2] : 0.0);
                hasTangents = true;
            }

            if (LastOf(groups, 13) is double[] end && end.Length >= 2)
            {
                endTangent = new GeoVector3(end[0], end[1], end.Length > 2 ? end[2] : 0.0);
                hasTangents = true;
            }

            return new DxfFitData(fitPoints, degree, fitTolerance)
            {
                StartTangent = startTangent,
                EndTangent = endTangent,
                TangentsExist = hasTangents,
            };
        }

        /// <summary>The codes of the body of a <c>SPLINE</c> record that say its curve, as <see cref="FitSplineAgain"/> reads them.</summary>
        private static readonly int[] SplineBodyCodes = { 10, 11, 12, 13, 40, 41, 42, 43, 44, 70, 71, 72, 73, 74 };

        /// <summary>The codes of the fit data of a <c>SPLINE</c> record: its points, tangents and fit tolerance.</summary>
        private static readonly int[] SplineFitCodes = { 11, 12, 13, 44 };

        /// <summary>
        /// Makes the body of the record an <c>entmod</c> gives a spline with fit points the spline AutoCAD 2021 makes of them
        /// (accoreconsole, psp3 probes): the fit points (11), tangents (12, 13) and tolerance (44) are the spline. Where one of
        /// them differs from the spline's the control points, knots, flags and counts are worked out anew through them as
        /// <see cref="PrepareFitSpline"/> does, whatever control points, knots, degree, flags (70) and counts the list carries,
        /// the cubic of chord knots, not periodic; points one after another within 1E-10 are one point, and a list of two points
        /// or more given to a spline with none makes it a spline of fit points. Where none of them differs the body groups the
        /// spline had are put back as they were, so that a curve that is not the library's own fit (a fit tolerance above
        /// 1E-10) is kept.
        /// </summary>
        /// <returns>False where AutoCAD answers nil: one fit point left of two or more, or points no spline passes through.</returns>
        private static bool FitSplineAgain(
            DxfSpline spline,
            List<KeyValuePair<int, object>> before,
            List<KeyValuePair<int, object>> record,
            List<KeyValuePair<int, object>> given
        )
        {
            // A list that carries fit points is the whole fit: a tangent (12, 13) it leaves out is taken out (AutoCAD 2021, psp3
            // probe t1_drop_tan), where a list of other changes leaves the spline's own.
            List<KeyValuePair<int, object>> fit = record;

            if (given.Exists(p => p.Key == 11))
            {
                fit = record.FindAll(p => p.Key != 12 && p.Key != 13);
                fit.AddRange(given.FindAll(p => p.Key == 12 || p.Key == 13));
            }

            int marker = record.FindIndex(p => p.Key == 100 && "AcDbSpline".Equals(p.Value as string));
            int count = record.FindAll(p => p.Key == 11).Count;

            if (spline == null || marker < 0 || count == 0 || !SplineBodyDiffers(before, fit, SplineBodyCodes))
            {
                return true;
            }

            if (count == 1)
            {
                return before.FindAll(p => p.Key == 11).Count < 2;
            }

            if (!SplineBodyDiffers(before, fit, SplineFitCodes))
            {
                // Only control points, knots, flags, degree or counts differ: AutoCAD takes them for nothing (psp3 probes p1, p5 to
                // p10, p14) and keeps the curve it has, which need not be the library's own fit (a fit tolerance above 1E-10).
                List<KeyValuePair<int, object>> kept = before.FindAll(p => Array.IndexOf(SplineBodyCodes, p.Key) >= 0);
                int at = record.FindIndex(p => Array.IndexOf(SplineBodyCodes, p.Key) >= 0);
                record.RemoveAll(p => Array.IndexOf(SplineBodyCodes, p.Key) >= 0);
                record.InsertRange(Math.Min(at < 0 ? marker + 1 : at, record.Count), kept);
                return true;
            }

            // The fit is the cubic of chord knots, not periodic, whatever the spline was (AutoCAD 2021, psp3 probes uni_add11,
            // sqrt_add11 and per_add11: points given to a spline of square-root or uniform knots, or to a periodic one, make
            // the chord fit of 70 1064).
            DxfFitData data = FitDataOf(fit, 3).Value;

            DxfSpline fitted;

            try
            {
                fitted = new DxfSpline { FitData = data };
            }
            catch (Exception exception)
                when (exception is ArgumentException
                    || exception is NotSupportedException
                    || exception is InvalidOperationException
                )
            {
                return false;
            }

            List<KeyValuePair<int, object>> made = LispEntityData.Read(fitted.Item.Groups, "SPLINE");
            int madeMarker = made.FindIndex(p => p.Key == 100 && "AcDbSpline".Equals(p.Value as string));
            KeyValuePair<int, object> normal = record.Find(p => p.Key == 210);
            record.RemoveAll(p => p.Key == 210 || Array.IndexOf(SplineBodyCodes, p.Key) >= 0);
            List<KeyValuePair<int, object>> body = made.GetRange(madeMarker + 1, made.Count - madeMarker - 1);

            if (normal.Value != null)
            {
                body.RemoveAll(p => p.Key == 210);
                body.Insert(0, normal);
            }

            record.InsertRange(Math.Min(marker + 1, record.Count), body);
            return true;
        }

        /// <summary>Whether the groups of the given <paramref name="codes"/> differ between two records of a <c>SPLINE</c>, in number and value.</summary>
        private static bool SplineBodyDiffers(
            List<KeyValuePair<int, object>> a,
            List<KeyValuePair<int, object>> b,
            int[] codes
        )
        {
            foreach (int code in codes)
            {
                List<KeyValuePair<int, object>> x = a.FindAll(p => p.Key == code);
                List<KeyValuePair<int, object>> y = b.FindAll(p => p.Key == code);

                if (x.Count != y.Count)
                {
                    return true;
                }

                for (int i = 0; i < x.Count; i++)
                {
                    bool same =
                        x[i].Value is double[] u && y[i].Value is double[] v ? u.SequenceEqual(v)
                        : x[i].Value is string || y[i].Value is string ? Equals(x[i].Value, y[i].Value)
                        : x[i].Value is IConvertible m && y[i].Value is IConvertible n
                            ? Convert.ToDouble(m, CultureInfo.InvariantCulture)
                                == Convert.ToDouble(n, CultureInfo.InvariantCulture)
                        : Equals(x[i].Value, y[i].Value);

                    if (!same)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>
        /// Builds a placement for a <c>SPLINE</c> defined only by fit points (group 11, no control points 10), fitting the cubic
        /// NURBS through them via <see cref="DxfSpline.FitData"/> as AutoCAD 2021 does.
        /// </summary>
        private static Placement PrepareFitSpline(
            CadCommandSession session,
            string layer,
            List<KeyValuePair<int, object>> groups
        )
        {
            int degree = LastOf(groups, 71) is int d ? d : 3;
            DxfFitData? made = FitDataOf(groups, degree);

            if (made == null)
            {
                return null;
            }

            DxfFitData fitData = made.Value;

            // Validate the fit up front before opening an edit step.
            try
            {
                var probe = new DxfSpline { FitData = fitData };
                _ = probe;
            }
            catch (Exception exception)
                when (exception is ArgumentException
                    || exception is NotSupportedException
                    || exception is InvalidOperationException
                )
            {
                return null;
            }

            DxfDatabase database = session.Document.Database;
            return (s, block, space) =>
            {
                EnsureLayer(s.Document, layer);
                var spline = new DxfSpline { FitData = fitData, Layer = layer };
                ApplyEntityLinetypeAndColor(database, spline, groups);
                ApplyCommonEntityLook(spline, groups);

                if (space != null)
                {
                    s.Append(space, spline);
                }
                else
                {
                    block.AppendEntity(spline);
                }

                return spline;
            };
        }

        /// <summary>
        /// A block reference made of a list: its block, point, scales and turn, and the attributes of a complex one (the lists of its
        /// ATTRIBs, put after it). Null where its block is not there or it has no point, and where the list says it has attributes
        /// but none are given (<paramref name="attributes"/> null): a block reference with attributes is made by <see cref="BeginComplex"/>.
        /// </summary>
        private static Placement PrepareInsert(
            CadCommandSession session,
            string layer,
            List<KeyValuePair<int, object>> groups,
            List<List<KeyValuePair<int, object>>> attributes
        )
        {
            DxfDatabase database = session.Document.Database;
            string blockName = groups.FindLast(p => p.Key == 2).Value as string;

            if (blockName == null || !database.BlockTable.Has(blockName))
            {
                return null;
            }

            double[] at = groups.FindLast(p => p.Key == 10).Value as double[];

            if (at == null || (attributes == null && HasAttributesFlag(groups)))
            {
                return null;
            }

            double Scale(int code, double missing) => RealOf(groups, code, missing);

            double rotation = CadUnits.NormalizeAngle(RealOf(groups, 50, 0.0));
            int Count(int code) => groups.FindLast(p => p.Key == code).Value is int whole ? whole : 0;

            // Columns (70) or rows (71) other than 0 make a MINSERT, as AutoCAD 2021 makes one; without them the spacings
            // (44, 45) are dropped.
            int columns = Count(70);
            int rows = Count(71);
            double columnSpacing = Scale(44, 0.0);
            double rowSpacing = Scale(45, 0.0);
            return (s, block, space) =>
            {
                EnsureLayer(s.Document, layer);
                var position = new GeoPoint3(at[0], at[1], at.Length > 2 ? at[2] : 0.0);
                var source = database.BlockTable[blockName] as DxfBlockTableRecord;
                bool array = columns != 0 || rows != 0;
                DxfBlockReference insert = array
                    ? new DxfMInsertBlock(position, source, 1, 1, 0.0, 0.0)
                    : new DxfBlockReference(position, source);

                insert.Rotation = rotation;
                insert.ScaleFactors = new GeoVector3(Scale(41, 1.0), Scale(42, 1.0), Scale(43, 1.0));
                insert.Layer = layer;

                ApplyEntityLinetypeAndColor(database, insert, groups);

                if (groups.FindLast(p => p.Key == 210).Value is double[] normal && normal.Length >= 3)
                {
                    var vector = new GeoVector3(normal[0], normal[1], normal[2]);

                    if (vector.Length > Tolerance.DefaultEqualVector)
                    {
                        insert.Normal = vector;
                    }
                }

                ApplyCommonEntityLook(insert, groups);

                if (space != null)
                {
                    s.Append(space, insert);
                }
                else
                {
                    block.AppendEntity(insert);
                }

                if (array)
                {
                    // As given, past the library's properties, which take counts of 1 and more: AutoCAD keeps -2. A count of 0 is
                    // written 1: AutoCAD keeps the 0, and its AUDIT then reports "Rows <= 0 ... was not repaired".
                    insert.Item.File.SetValues(
                        insert.Item,
                        new[]
                        {
                            new KeyValuePair<int, string>(
                                70,
                                (columns == 0 ? 1 : columns).ToString(CultureInfo.InvariantCulture)
                            ),
                            new KeyValuePair<int, string>(
                                71,
                                (rows == 0 ? 1 : rows).ToString(CultureInfo.InvariantCulture)
                            ),
                            new KeyValuePair<int, string>(44, GeometryHelper.Export.Numbers.Exact(columnSpacing)),
                            new KeyValuePair<int, string>(45, GeometryHelper.Export.Numbers.Exact(rowSpacing)),
                        },
                        new[] { 100, 70, 71, 44, 45 },
                        true
                    );
                }

                if (attributes != null)
                {
                    foreach (List<KeyValuePair<int, object>> given in attributes)
                    {
                        DxfAttributeReference attribute = NewAttribute(s.Document, given);
                        insert.AttributeCollection.AppendAttribute(attribute);

                        // An attribute held by another point is placed as a text is, where its list gives that point.
                        if (
                            (
                                attribute.HorizontalMode != DxfTextHorizontalMode.TextLeft
                                || attribute.VerticalMode != DxfTextVerticalMode.TextBase
                            ) && given.Any(g => g.Key == 11)
                        )
                        {
                            AlignText(s.Document, attribute);
                        }
                    }

                    // The SEQEND takes the current linetype and colour, not the INSERT's or the attributes' (AutoCAD 2021, console, l2p2 pf).
                    if (attributes.Count > 0)
                    {
                        CadCommands.GiveSequenceEndTheCurrentLook(insert);
                    }
                }

                return insert;
            };
        }

        /// <summary>Applies the last linetype (group 6) and ACI colour (group 62) from <paramref name="groups"/> to a newly built entity.</summary>
        private static void ApplyEntityLinetypeAndColor(
            DxfDatabase database,
            DxfEntity entity,
            List<KeyValuePair<int, object>> groups
        )
        {
            if (
                groups.FindLast(p => p.Key == 6).Value is string linetype
                && !string.Equals(linetype, "ByLayer", StringComparison.OrdinalIgnoreCase)
                && (
                    string.Equals(linetype, "ByBlock", StringComparison.OrdinalIgnoreCase)
                    || CadLinetypes.CanBeGiven(database, linetype)
                )
            )
            {
                entity.Linetype = linetype;
            }

            if (groups.FindLast(p => p.Key == 62).Value is int colour && colour >= 0 && colour <= 255)
            {
                entity.Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, (short)colour);
            }
        }

        /// <summary>Applies common entity display groups (48 ltscale, 60 visibility, 370 lineweight, 420 true colour, 440 transparency) to a newly built entity.</summary>
        private static void ApplyCommonEntityLook(DxfEntity entity, List<KeyValuePair<int, object>> groups)
        {
            object ltscaleVal = groups.FindLast(p => p.Key == 48).Value;

            if (ltscaleVal is double scaleReal && scaleReal > 0.0)
            {
                entity.LinetypeScale = scaleReal;
            }
            else if (ltscaleVal is int scaleInt && scaleInt > 0)
            {
                entity.LinetypeScale = scaleInt;
            }

            if (groups.FindLast(p => p.Key == 60).Value is int invisible)
            {
                entity.Visible = invisible == 0;
            }

            if (groups.FindLast(p => p.Key == 370).Value is int weight && IsEntityLineWeight(weight))
            {
                entity.LineWeight = (DxfLineWeight)weight;
            }

            if (groups.FindLast(p => p.Key == 420).Value is int rgb)
            {
                entity.Color = DxfColor.FromRgb(
                    (byte)((rgb >> 16) & 0xFF),
                    (byte)((rgb >> 8) & 0xFF),
                    (byte)(rgb & 0xFF)
                );
            }

            if (groups.FindLast(p => p.Key == 440).Value is int transparency)
            {
                entity.Transparency = DxfTransparency.OfValue(transparency);
            }
        }

        #endregion
    }
}
