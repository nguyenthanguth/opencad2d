using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using GeometryHelper;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// OOPS as AutoCAD's: the objects the last ERASE, BLOCK or WBLOCK took out of the drawing come back, as they were, with
    /// no question and no message. Only the last set comes back: a second OOPS does nothing, and one after an erase that was
    /// undone does nothing either, the objects being there.
    /// </summary>
    /// <remarks>
    /// Each erased object's raw DXF records (including follower VERTEX/ATTRIB/SEQEND records) and any transitively owned
    /// OBJECTS-section records are kept along with its position in its space. OOPS splices those records back into their
    /// original position in the space and replaces the database inside one undo step, preserving each entity's original DXF
    /// handle, block order and <c>entlast</c> / <c>SELECT Last</c>, as AutoCAD 2021's unerase does.
    /// </remarks>
    internal static partial class CadCommands
    {
        /// <summary>One erased entity's raw DXF records and original position within its space.</summary>
        private sealed class ErasedEntry
        {
            public ErasedEntry(string handle, ulong rootHandle, int originalIndex, byte[] bytes)
            {
                Handle = handle;
                RootHandle = rootHandle;
                OriginalIndex = originalIndex;
                Bytes = bytes;
            }

            public string Handle { get; }

            public ulong RootHandle { get; }

            public int OriginalIndex { get; }

            public byte[] Bytes { get; }
        }

        /// <summary>An OBJECTS-section record transitively owned by an erased entity.</summary>
        private sealed class OwnedObjectEntry
        {
            public OwnedObjectEntry(ulong handle, ulong rootEntityHandle, byte[] bytes)
            {
                Handle = handle;
                RootEntityHandle = rootEntityHandle;
                Bytes = bytes;
            }

            public ulong Handle { get; }

            public ulong RootEntityHandle { get; }

            public byte[] Bytes { get; }
        }

        /// <summary>A splice point in the current DXF byte buffer, sorted by offset with sequence tie-break.</summary>
        private readonly struct ByteInsertion
        {
            public ByteInsertion(int offset, int sequence, byte[] bytes)
            {
                Offset = offset;
                Sequence = sequence;
                Bytes = bytes;
            }

            public int Offset { get; }

            public int Sequence { get; }

            public byte[] Bytes { get; }
        }

        /// <summary>The objects a document's last erase took, with their raw records, original handles and space order.</summary>
        private sealed class ErasedSet
        {
            public ErasedSet(
                IReadOnlyList<ErasedEntry> entries,
                IReadOnlyList<OwnedObjectEntry> ownedObjects,
                IReadOnlyList<string> handles,
                IReadOnlyList<string> originalHandles,
                string space,
                DxfSpaceKind spaceKind,
                string blockName,
                string ownerHandle,
                IReadOnlyDictionary<string, int> spaceOrder,
                DxfDatabase sourceDatabase = null,
                IReadOnlyList<DxfEntity> capturedEntities = null,
                IReadOnlyList<DxfEntity> originalEntities = null
            )
            {
                Entries = entries;
                OwnedObjects = ownedObjects;
                Handles = handles;
                OriginalHandles = originalHandles;
                Space = space;
                SpaceKind = spaceKind;
                BlockName = blockName;
                OwnerHandle = ownerHandle;
                SpaceOrder = spaceOrder;
                SourceDatabase = sourceDatabase;
                CapturedEntities = capturedEntities;
                OriginalEntities = originalEntities;
            }

            public IReadOnlyList<ErasedEntry> Entries { get; }

            public IReadOnlyList<OwnedObjectEntry> OwnedObjects { get; }

            public IReadOnlyList<string> Handles { get; }

            public IReadOnlyList<string> OriginalHandles { get; }

            public string Space { get; }

            public DxfSpaceKind SpaceKind { get; }

            public string BlockName { get; }

            public string OwnerHandle { get; }

            public IReadOnlyDictionary<string, int> SpaceOrder { get; }

            public DxfDatabase SourceDatabase { get; }

            public IReadOnlyList<DxfEntity> CapturedEntities { get; }

            public IReadOnlyList<DxfEntity> OriginalEntities { get; }
        }

        private static readonly ConditionalWeakTable<CadDocument, ErasedSet> LastErased =
            new ConditionalWeakTable<CadDocument, ErasedSet>();

        private static void SortEntries(List<ErasedEntry> entries)
        {
            entries.Sort(
                (a, b) =>
                {
                    int cmp = a.OriginalIndex.CompareTo(b.OriginalIndex);
                    return cmp != 0 ? cmp : string.CompareOrdinal(a.Handle, b.Handle);
                }
            );
        }

        /// <summary>
        /// Keeps the objects about to be erased for OOPS, in place of those the last erase kept; called by ERASE and by the
        /// commands that take objects out into a block, before they erase them.
        /// </summary>
        internal static void RememberErased(CadCommandContext c, IReadOnlyList<string> handles)
        {
            LastErased.Remove(c.Document);
            ErasedSet set = CaptureErased(c, handles);

            if (set != null && set.Entries.Count > 0)
            {
                var sorted = new List<ErasedEntry>(set.Entries);
                SortEntries(sorted);
                LastErased.Add(
                    c.Document,
                    new ErasedSet(
                        sorted,
                        set.OwnedObjects,
                        set.Handles,
                        set.OriginalHandles,
                        set.Space,
                        set.SpaceKind,
                        set.BlockName,
                        set.OwnerHandle,
                        set.SpaceOrder
                    )
                );
            }
        }

        private static ErasedSet CaptureErased(CadCommandContext c, IReadOnlyList<string> handles)
        {
            if (handles.Count == 0)
            {
                return null;
            }

            CadSpace workingSpace = c.Document.WorkingSpace;
            DxfBlockTableRecord block = workingSpace.Block;
            block.WalkedItems(out DxfSpace dxfSpace, out _, out _);
            DxfSpaceKind spaceKind = dxfSpace.Kind;
            string blockName = block.Name;
            string ownerHandle = block.Handle;
            DxfFile file = c.Database.File;

            // Record the exact pre-erase order of every live entity in the space so OOPS puts each erased entity back at
            // its original position (before anything drawn afterwards, keeping entlast and entnext order as AutoCAD 2021).
            var spaceOrder = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            int position = 0;

            foreach (DxfEntity live in block)
            {
                if (!live.IsErased && !string.IsNullOrEmpty(live.Handle) && !spaceOrder.ContainsKey(live.Handle))
                {
                    spaceOrder[live.Handle] = position++;
                }
            }

            List<string> originalHandles = handles.ToList();
            string space = workingSpace.Name;
            var originalEntities = new List<DxfEntity>(handles.Count);
            var capturedHandles = new List<string>(handles.Count);
            var capturedEntities = new List<DxfEntity>(handles.Count);
            var entries = new List<ErasedEntry>(handles.Count);
            var rootByRecordHandle = new Dictionary<ulong, ulong>();

            foreach (string handle in originalHandles)
            {
                DxfEntity entity = c.Document.FindEntity(handle);
                originalEntities.Add(entity);

                if (entity == null || entity.IsErased || (entity is DxfViewport viewport && viewport.Number == 1))
                {
                    continue;
                }

                List<DxfFile.Rec> records = file.RecordsOf(entity.Item);

                if (records.Count == 0)
                {
                    continue;
                }

                byte[] entityBytes = ConcatRecords(records);

                if (entityBytes.Length == 0)
                {
                    continue;
                }

                ulong rootHandle = ParseHexHandle(handle);
                int index = spaceOrder.TryGetValue(handle, out int foundIndex) ? foundIndex : int.MaxValue;
                capturedHandles.Add(handle);
                capturedEntities.Add(entity);
                entries.Add(new ErasedEntry(handle, rootHandle, index, entityBytes));

                foreach (DxfFile.Rec rec in records)
                {
                    if (ReadRecordHandleAndOwner(rec, out ulong recHandle, out _, out _) && recHandle != 0)
                    {
                        rootByRecordHandle[recHandle] = rootHandle;
                    }
                }
            }

            IReadOnlyList<OwnedObjectEntry> ownedObjects =
                entries.Count > 0 && file.HoldsObjects
                    ? CaptureOwnedObjects(file, rootByRecordHandle)
                    : Array.Empty<OwnedObjectEntry>();

            return new ErasedSet(
                entries,
                ownedObjects,
                capturedHandles,
                originalHandles,
                space,
                spaceKind,
                blockName,
                ownerHandle,
                spaceOrder,
                c.Database,
                capturedEntities,
                originalEntities
            );
        }

        private static void CommitErased(CadCommandContext c, ErasedSet captured)
        {
            if (captured == null)
            {
                return;
            }

            bool sameDatabase =
                captured.SourceDatabase != null
                && ReferenceEquals(c.Database, captured.SourceDatabase)
                && captured.OriginalEntities != null
                && captured.CapturedEntities != null;

            bool anyErased = false;

            for (int i = 0; i < captured.OriginalHandles.Count; i++)
            {
                bool erased = sameDatabase
                    ? captured.OriginalEntities[i] == null || captured.OriginalEntities[i].IsErased
                    : c.Document.FindEntity(captured.OriginalHandles[i]) == null;

                if (erased)
                {
                    anyErased = true;
                    break;
                }
            }

            if (!anyErased)
            {
                return;
            }

            LastErased.Remove(c.Document);

            if (captured.Entries.Count == 0)
            {
                return;
            }

            var goneEntries = new List<ErasedEntry>();
            var goneHandles = new List<string>();
            var goneRoots = new HashSet<ulong>();

            for (int i = 0; i < captured.Handles.Count; i++)
            {
                bool erased = sameDatabase
                    ? captured.CapturedEntities[i] == null || captured.CapturedEntities[i].IsErased
                    : c.Document.FindEntity(captured.Handles[i]) == null;

                if (erased)
                {
                    ErasedEntry entry = captured.Entries[i];
                    goneEntries.Add(entry);
                    goneHandles.Add(captured.Handles[i]);
                    goneRoots.Add(entry.RootHandle);
                }
            }

            if (goneEntries.Count == 0)
            {
                return;
            }

            // Sort erased entries by original space index (with handle tie-break) so multi-entity OOPS preserves exact order.
            SortEntries(goneEntries);

            List<OwnedObjectEntry> goneOwned =
                captured.OwnedObjects.Count > 0
                    ? captured.OwnedObjects.Where(o => goneRoots.Contains(o.RootEntityHandle)).ToList()
                    : new List<OwnedObjectEntry>();

            LastErased.Add(
                c.Document,
                new ErasedSet(
                    goneEntries,
                    goneOwned,
                    goneHandles,
                    goneHandles,
                    captured.Space,
                    captured.SpaceKind,
                    captured.BlockName,
                    captured.OwnerHandle,
                    captured.SpaceOrder
                )
            );
        }

        private static IEnumerable<CadPrompt> Oops(CadCommandContext c)
        {
            if (!LastErased.TryGetValue(c.Document, out ErasedSet set))
            {
                yield break;
            }

            LastErased.Remove(c.Document);

            // An erase undone has its objects back already: nothing is restored twice.
            if (set.Entries.Count == 0 || set.Handles.Any(h => c.Document.FindEntity(h) != null))
            {
                yield break;
            }

            CadSpace targetSpace = FindOopsSpace(c.Document, set.Space);

            if (targetSpace == null)
            {
                yield break;
            }

            DxfDatabase restoredDatabase;

            try
            {
                restoredDatabase = BuildRestoredDatabase(c.Database, targetSpace, set);
            }
            catch (Exception exception) when (!(exception is OutOfMemoryException))
            {
                GeometryHelperLog.Warn("CadCommands: the objects kept for OOPS could not be restored.", exception);
                c.Write("The objects could not be restored: " + exception.Message);
                yield break;
            }

            if (restoredDatabase == null)
            {
                yield break;
            }

            c.Apply(null, s =>
            {
                s.Document.ReplaceDatabase(restoredDatabase);
                CadSpace reboundSpace = FindOopsSpace(s.Document, set.Space) ?? s.Document.WorkingSpace;

                foreach (ErasedEntry entry in set.Entries)
                {
                    DxfEntity restored = s.Document.FindEntity(entry.Handle);

                    if (restored != null && !restored.IsErased)
                    {
                        s.Added(reboundSpace, restored);
                    }
                }
            });
        }

        private static CadSpace FindOopsSpace(CadDocument document, string spaceName)
        {
            if (
                document.WorkingSpace != null
                && string.Equals(document.WorkingSpace.Name, spaceName, StringComparison.Ordinal)
            )
            {
                return document.WorkingSpace;
            }

            return document.Spaces.FirstOrDefault(s => string.Equals(s.Name, spaceName, StringComparison.Ordinal));
        }

        private static DxfDatabase BuildRestoredDatabase(DxfDatabase current, CadSpace targetSpace, ErasedSet set)
        {
            DxfBlockTableRecord targetBlock = targetSpace.Block;
            targetBlock.WalkedItems(out DxfSpace targetDxfSpace, out _, out _);

            if (
                targetDxfSpace.Kind != set.SpaceKind
                || (
                    !string.IsNullOrEmpty(set.OwnerHandle)
                    && !string.Equals(targetBlock.Handle, set.OwnerHandle, StringComparison.OrdinalIgnoreCase)
                )
            )
            {
                return null;
            }

            byte[] currentBytes;

            using (var saved = new MemoryStream())
            {
                current.Save(saved);
                currentBytes = saved.ToArray();
            }

            DxfFile savedFile = DxfFile.OpenText(currentBytes, currentBytes.Length);
            DxfSpace savedSpace = ResolveSavedSpace(
                savedFile,
                set.SpaceKind,
                targetBlock.Name,
                out DxfFileBlock savedBlock
            );

            if (savedSpace == null)
            {
                return null;
            }

            string blockSearchName =
                set.SpaceKind == DxfSpaceKind.Block && savedBlock?.Tail == null ? targetBlock.Name : null;
            FindSectionEnds(currentBytes, blockSearchName, out int entitiesEnd, out int objectsEnd, out int blockEnd);

            int spaceEndOffset =
                set.SpaceKind == DxfSpaceKind.Block
                    ? (savedBlock?.Tail != null ? savedFile.RecordAt(savedBlock.Tail, 0).Start : blockEnd)
                    : entitiesEnd;

            if (spaceEndOffset < 0)
            {
                return null;
            }

            // Collect (originalIndex, byteStart) of every live entity in the target space.
            int liveCount = savedSpace.Count;
            var liveIndices = new int[liveCount];
            var liveOffsets = new int[liveCount];

            for (int i = 0; i < liveCount; i++)
            {
                DxfItem liveItem = savedSpace[i];
                string liveHandle = liveItem.Handle;
                liveIndices[i] =
                    !string.IsNullOrEmpty(liveHandle) && set.SpaceOrder.TryGetValue(liveHandle, out int oldIdx)
                        ? oldIdx
                        : int.MaxValue;
                liveOffsets[i] = savedFile.RecordAt(liveItem, 0).Start;
            }

            var insertions = new List<ByteInsertion>(set.Entries.Count + set.OwnedObjects.Count);
            int sequence = 0;

            foreach (ErasedEntry entry in set.Entries)
            {
                int insertOffset = spaceEndOffset;

                for (int i = 0; i < liveCount; i++)
                {
                    if (liveIndices[i] > entry.OriginalIndex)
                    {
                        insertOffset = liveOffsets[i];
                        break;
                    }
                }

                insertions.Add(new ByteInsertion(insertOffset, sequence++, entry.Bytes));
            }

            if (set.OwnedObjects.Count > 0 && objectsEnd >= 0)
            {
                Dictionary<ulong, KeyValuePair<DxfFile.Rec, bool>> currentObjects = savedFile.HoldsObjects
                    ? savedFile.ReadObjects()
                    : null;

                foreach (OwnedObjectEntry owned in set.OwnedObjects)
                {
                    if (currentObjects == null || !currentObjects.ContainsKey(owned.Handle))
                    {
                        insertions.Add(new ByteInsertion(objectsEnd, sequence++, owned.Bytes));
                    }
                }
            }

            insertions.Sort(
                (a, b) =>
                {
                    int cmp = a.Offset.CompareTo(b.Offset);
                    return cmp != 0 ? cmp : a.Sequence.CompareTo(b.Sequence);
                }
            );

            int extraLength = 0;

            for (int i = 0; i < insertions.Count; i++)
            {
                extraLength += insertions[i].Bytes.Length;
            }

            byte[] spliced = new byte[currentBytes.Length + extraLength];
            int srcCursor = 0;
            int dstCursor = 0;

            for (int i = 0; i < insertions.Count; i++)
            {
                ByteInsertion insertion = insertions[i];

                if (insertion.Offset > srcCursor)
                {
                    int chunk = insertion.Offset - srcCursor;
                    Buffer.BlockCopy(currentBytes, srcCursor, spliced, dstCursor, chunk);
                    srcCursor = insertion.Offset;
                    dstCursor += chunk;
                }

                Buffer.BlockCopy(insertion.Bytes, 0, spliced, dstCursor, insertion.Bytes.Length);
                dstCursor += insertion.Bytes.Length;
            }

            if (srcCursor < currentBytes.Length)
            {
                Buffer.BlockCopy(currentBytes, srcCursor, spliced, dstCursor, currentBytes.Length - srcCursor);
            }

            return DxfDatabase.Open(spliced, spliced.Length);
        }

        private static DxfSpace ResolveSavedSpace(
            DxfFile file,
            DxfSpaceKind kind,
            string blockName,
            out DxfFileBlock foundBlock
        )
        {
            foundBlock = null;

            if (kind == DxfSpaceKind.Model)
            {
                return file.ModelSpace;
            }

            if (kind == DxfSpaceKind.Paper)
            {
                return file.PaperSpace;
            }

            foreach (KeyValuePair<string, DxfFileBlock> entry in file.Blocks)
            {
                if (string.Equals(entry.Value.Name, blockName, StringComparison.OrdinalIgnoreCase))
                {
                    foundBlock = entry.Value;
                    return entry.Value.Items;
                }
            }

            return null;
        }

        private static byte[] ConcatRecords(List<DxfFile.Rec> records)
        {
            int total = 0;

            for (int i = 0; i < records.Count; i++)
            {
                total += records[i].End - records[i].Start;
            }

            byte[] buffer = new byte[total];
            int at = 0;

            for (int i = 0; i < records.Count; i++)
            {
                DxfFile.Rec rec = records[i];
                int len = rec.End - rec.Start;
                Buffer.BlockCopy(rec.Bytes, rec.Start, buffer, at, len);
                at += len;
            }

            return buffer;
        }

        /// <summary>
        /// Finds every OBJECTS-section record transitively owned (via non-braced group 330) by any handle in
        /// <paramref name="rootByHandle"/>, preserving their original bytes so OOPS restores extension dictionaries,
        /// fields and image reactors that <c>DxfFile.Clean</c> removed on erase.
        /// </summary>
        private static List<OwnedObjectEntry> CaptureOwnedObjects(DxfFile file, Dictionary<ulong, ulong> rootByHandle)
        {
            var result = new List<OwnedObjectEntry>();

            if (rootByHandle.Count == 0)
            {
                return result;
            }

            Dictionary<ulong, KeyValuePair<DxfFile.Rec, bool>> allObjects = file.ReadObjects();

            if (allObjects == null || allObjects.Count == 0)
            {
                return result;
            }

            var owners = new List<KeyValuePair<ulong, KeyValuePair<ulong, DxfFile.Rec>>>();

            foreach (KeyValuePair<ulong, KeyValuePair<DxfFile.Rec, bool>> kv in allObjects)
            {
                DxfFile.Rec rec = kv.Value.Key;

                if (
                    ReadRecordHandleAndOwner(rec, out ulong handle, out ulong owner, out bool hasOwner)
                    && hasOwner
                    && handle != 0
                )
                {
                    owners.Add(
                        new KeyValuePair<ulong, KeyValuePair<ulong, DxfFile.Rec>>(
                            handle,
                            new KeyValuePair<ulong, DxfFile.Rec>(owner, rec)
                        )
                    );
                }
            }

            // Deterministic handle order so dictionary iteration never affects output order.
            owners.Sort((a, b) => a.Key.CompareTo(b.Key));
            var taken = new HashSet<ulong>();
            bool added;

            do
            {
                added = false;

                for (int i = 0; i < owners.Count; i++)
                {
                    ulong handle = owners[i].Key;

                    if (taken.Contains(handle))
                    {
                        continue;
                    }

                    ulong owner = owners[i].Value.Key;

                    if (rootByHandle.TryGetValue(owner, out ulong root))
                    {
                        taken.Add(handle);
                        rootByHandle[handle] = root;
                        DxfFile.Rec rec = owners[i].Value.Value;
                        byte[] bytes = new byte[rec.End - rec.Start];
                        Buffer.BlockCopy(rec.Bytes, rec.Start, bytes, 0, bytes.Length);
                        result.Add(new OwnedObjectEntry(handle, root, bytes));
                        added = true;
                    }
                }
            } while (added);

            return result;
        }

        private static bool ReadRecordHandleAndOwner(
            DxfFile.Rec record,
            out ulong handle,
            out ulong owner,
            out bool hasOwner
        )
        {
            handle = 0;
            owner = 0;
            hasOwner = false;
            bool hasHandle = false;
            bool braced = false;
            int at = record.Start;
            bool first = true;

            while (TryNextDxfGroup(record.Bytes, record.End, ref at, out _, out int code, out int vStart, out int vEnd))
            {
                if (first)
                {
                    first = false;
                    continue;
                }

                if (code == 999)
                {
                    continue;
                }

                if (code == 102)
                {
                    braced = StartsWithOpenBrace(record.Bytes, vStart, vEnd);
                    continue;
                }

                if (braced)
                {
                    continue;
                }

                if (code == 5 && !hasHandle)
                {
                    hasHandle = TryParseHex(record.Bytes, vStart, vEnd, out handle);
                }
                else if (code == 330 && !hasOwner)
                {
                    hasOwner = TryParseHex(record.Bytes, vStart, vEnd, out owner);
                }

                if (hasHandle && hasOwner)
                {
                    break;
                }
            }

            return hasHandle;
        }

        private static void FindSectionEnds(
            byte[] bytes,
            string blockName,
            out int entitiesEnd,
            out int objectsEnd,
            out int blockEnd
        )
        {
            entitiesEnd = -1;
            objectsEnd = -1;
            blockEnd = -1;

            string currentSection = null;
            bool inSectionHeader = false;
            bool inBlockHeader = false;
            bool matchedBlock = false;
            int at = 0;

            while (
                TryNextDxfGroup(
                    bytes,
                    bytes.Length,
                    ref at,
                    out int groupStart,
                    out int code,
                    out int vStart,
                    out int vEnd
                )
            )
            {
                if (code == 0)
                {
                    string type = TrimmedAscii(bytes, vStart, vEnd);

                    if (type == "SECTION")
                    {
                        inSectionHeader = true;
                        inBlockHeader = false;
                    }
                    else if (type == "ENDSEC")
                    {
                        if (currentSection == "ENTITIES")
                        {
                            entitiesEnd = groupStart;
                        }
                        else if (currentSection == "OBJECTS")
                        {
                            objectsEnd = groupStart;
                        }

                        currentSection = null;
                        inSectionHeader = false;
                        inBlockHeader = false;
                    }
                    else if (currentSection == "BLOCKS")
                    {
                        if (type == "BLOCK")
                        {
                            inBlockHeader = true;
                            matchedBlock = false;
                        }
                        else if (type == "ENDBLK")
                        {
                            if (matchedBlock)
                            {
                                blockEnd = groupStart;
                            }

                            inBlockHeader = false;
                            matchedBlock = false;
                        }
                        else
                        {
                            inBlockHeader = false;
                        }
                    }
                    else
                    {
                        inSectionHeader = false;
                    }
                }
                else if (code == 2)
                {
                    if (inSectionHeader)
                    {
                        currentSection = TrimmedAscii(bytes, vStart, vEnd);
                        inSectionHeader = false;
                    }
                    else if (inBlockHeader && blockName != null)
                    {
                        string found = TrimmedUtf8(bytes, vStart, vEnd);

                        if (string.Equals(found, blockName, StringComparison.OrdinalIgnoreCase))
                        {
                            matchedBlock = true;
                        }
                    }
                }
            }
        }

        private static bool TryNextDxfGroup(
            byte[] bytes,
            int end,
            ref int at,
            out int groupStart,
            out int code,
            out int valueStart,
            out int valueEnd
        )
        {
            groupStart = at;
            code = 0;
            valueStart = 0;
            valueEnd = 0;

            if (at >= end)
            {
                return false;
            }

            int codeEnd = FindLineEnd(bytes, at, end, out int next);

            if (!TryParseAsciiInt(bytes, at, codeEnd, out code) || next > end)
            {
                return false;
            }

            valueStart = next;
            valueEnd = FindLineEnd(bytes, valueStart, end, out at);
            return true;
        }

        private static int FindLineEnd(byte[] bytes, int start, int end, out int nextLine)
        {
            for (int i = start; i < end; i++)
            {
                byte b = bytes[i];

                if (b == (byte)'\n')
                {
                    nextLine = i + 1;
                    return i > start && bytes[i - 1] == (byte)'\r' ? i - 1 : i;
                }

                if (b == (byte)'\r')
                {
                    nextLine = i + 1 < end && bytes[i + 1] == (byte)'\n' ? i + 2 : i + 1;
                    return i;
                }
            }

            nextLine = end;
            return end;
        }

        private static bool TryParseAsciiInt(byte[] bytes, int start, int end, out int value)
        {
            value = 0;
            TrimSpan(bytes, ref start, ref end);

            if (start >= end)
            {
                return false;
            }

            bool negative = false;

            if (bytes[start] == (byte)'-')
            {
                negative = true;
                start++;
            }
            else if (bytes[start] == (byte)'+')
            {
                start++;
            }

            if (start >= end)
            {
                return false;
            }

            int result = 0;

            for (int i = start; i < end; i++)
            {
                int digit = bytes[i] - (byte)'0';

                if ((uint)digit > 9u)
                {
                    return false;
                }

                result = result * 10 + digit;
            }

            value = negative ? -result : result;
            return true;
        }

        private static bool TryParseHex(byte[] bytes, int start, int end, out ulong value)
        {
            value = 0;
            TrimSpan(bytes, ref start, ref end);

            if (start >= end)
            {
                return false;
            }

            ulong result = 0;

            for (int i = start; i < end; i++)
            {
                byte b = bytes[i];
                uint digit;

                if (b >= (byte)'0' && b <= (byte)'9')
                {
                    digit = (uint)(b - (byte)'0');
                }
                else if (b >= (byte)'A' && b <= (byte)'F')
                {
                    digit = (uint)(b - (byte)'A' + 10);
                }
                else if (b >= (byte)'a' && b <= (byte)'f')
                {
                    digit = (uint)(b - (byte)'a' + 10);
                }
                else
                {
                    return false;
                }

                result = (result << 4) | digit;
            }

            value = result;
            return true;
        }

        private static ulong ParseHexHandle(string handle) =>
            ulong.TryParse(handle, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ulong value) ? value : 0;

        private static bool StartsWithOpenBrace(byte[] bytes, int start, int end)
        {
            TrimSpan(bytes, ref start, ref end);
            return start < end && bytes[start] == (byte)'{';
        }

        private static string TrimmedAscii(byte[] bytes, int start, int end)
        {
            TrimSpan(bytes, ref start, ref end);
            return start < end ? Encoding.ASCII.GetString(bytes, start, end - start) : string.Empty;
        }

        private static string TrimmedUtf8(byte[] bytes, int start, int end)
        {
            TrimSpan(bytes, ref start, ref end);
            return start < end ? Encoding.UTF8.GetString(bytes, start, end - start) : string.Empty;
        }

        private static void TrimSpan(byte[] bytes, ref int start, ref int end)
        {
            while (start < end && (bytes[start] == (byte)' ' || bytes[start] == (byte)'\t'))
            {
                start++;
            }

            while (end > start && (bytes[end - 1] == (byte)' ' || bytes[end - 1] == (byte)'\t'))
            {
                end--;
            }
        }
    }
}
