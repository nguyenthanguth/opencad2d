using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>How objects are picked in the document: groups taken whole (PICKSTYLE), overlapping objects cycled through (SELECTIONCYCLING), and objects selected before a command taken by it (PICKFIRST).</summary>
    public sealed partial class CadDocument
    {
        /// <summary>
        /// Gets or sets PICKSTYLE, as AutoCAD's: bit 1 (values 1 and 3) picks a selectable group whole when one of its objects
        /// is picked, bit 2 (values 2 and 3) includes the boundary objects of an associative hatch when the hatch is selected,
        /// and 0 selects each object alone. Default is 1. Ctrl+Shift+A switches bit 1 on and off. Kept by the presenter, not in
        /// the drawing, as AutoCAD keeps it in the registry.
        /// </summary>
        public int PickStyle { get; set; } = 1;

        /// <summary>
        /// Gets or sets SELECTIONCYCLING (-2 to 2), as AutoCAD 2021's: 2 (the default) for the list of the objects under
        /// a pick where more than one lies there, 1 for cycling through them with Shift+Space only, 0 off, and -1/-2 off
        /// while remembering the 1/2 list-box choice; the window shows the list and cycles. Kept by the presenter, not in
        /// the drawing. Ctrl+W negates it (2 ↔ -2, 1 ↔ -1, and 0 → 2), as AutoCAD 2021's does; the command
        /// SELECTIONCYCLING sets it.
        /// </summary>
        public int SelectionCycling { get; set; } = 2;

        /// <summary>
        /// Gets or sets PICKFIRST, as AutoCAD's: 1 (the default) lets a command that works on objects (MOVE, ERASE) take those
        /// selected before it started; 0 makes it ask "Select objects:" whatever is selected. Kept by the presenter, not in the
        /// drawing, as AutoCAD keeps it in the registry; the variable PICKFIRST sets it.
        /// </summary>
        public int PickFirst { get; set; } = 1;

        /// <summary>
        /// Gets or sets PICKADD, as AutoCAD's: 2 (the default) and 1 add each object picked, or taken by a window, to those
        /// selected, Shift taking it out, and 2 also keeps objects selected after a typed SELECT command; 0 makes what is picked
        /// last the selection, Shift adding to it. Kept by the presenter, not in the drawing, as AutoCAD keeps it in the
        /// registry; the variable PICKADD sets it.
        /// </summary>
        public int PickAdd { get; set; } = 2;

        /// <summary>Gets or sets OSOPTIONS (0..7, default 3, AutoCAD's initial value): bit 1 ignores hatch objects for object
        /// snaps, bit 4 the origin ends of dimension extension lines.</summary>
        internal int OsnapOptions { get; set; } = 3;

        /// <summary>Gets or sets GRIPS (0..2, default 2): 0 hides grips, 1 shows grips without polyline segment midpoints, 2 shows all.</summary>
        internal int Grips { get; set; } = 2;

        /// <summary>Gets or sets GRIPOBJLIMIT (0..32767, default 100): suppresses all grips when selection count exceeds this; 0 always shows grips.</summary>
        internal int GripObjLimit { get; set; } = 100;

        /// <summary>Gets or sets GRIPSUBOBJMODE (0..3, default 1): bitcode controlling whether grips become hot on subobject selection.</summary>
        internal int GripSubobjMode { get; set; } = 1;

        /// <summary>Gets or sets GRIPMULTIFUNCTIONAL (0..3, default 3): bit 1 Ctrl-cycling, bit 2 hover menu.</summary>
        internal int GripMultifunctional { get; set; } = 3;

        /// <summary>Gets or sets GRIPSIZE (1..255, default 5): grip box size in device-independent pixels.</summary>
        internal int GripSize { get; set; } = 5;

        /// <summary>Gets or sets GRIPCOLOR (1..255, default 150): ACI colour index of unselected grips.</summary>
        internal int GripColor { get; set; } = 150;

        /// <summary>Gets or sets GRIPHOT (1..255, default 12): ACI colour index of hot (selected) grips.</summary>
        internal int GripHot { get; set; } = 12;

        /// <summary>Gets or sets GRIPHOVER (1..255, default 11): ACI colour index of hovered grips.</summary>
        internal int GripHover { get; set; } = 11;

        /// <summary>Gets or sets GRIPCONTOUR (1..255, default 251): ACI colour index of grip outlines.</summary>
        internal int GripContour { get; set; } = 251;

        /// <summary>Gets or sets GRIPDYNCOLOR (1..255, default 140): ACI colour index of dynamic block custom grips.</summary>
        internal int GripDynamicColor { get; set; } = 140;

        /// <summary>Gets or sets GRIPTIPS (0..1, default 1): 1 shows grip tips on hover, 0 hides them.</summary>
        internal int GripTips { get; set; } = 1;

        /// <summary>Gets or sets CENTERMT (0..1, default 0): controls how grips stretch horizontally centred MTEXT.</summary>
        internal int CenterMText { get; set; }

        /// <summary>
        /// Gets or sets ANNOAUTOSCALE, as AutoCAD's: whether the annotative objects of model space are shown at the scale CANNOSCALE is
        /// changed to, which they are given as OBJECTSCALE gives it. Positive switches it on, negative off, and the size says which
        /// objects (probed on AutoCAD 2021, texts on layers that are on, locked, frozen and off): 1 those on layers that are on, thawed and
        /// not locked, 2 those on layers that are on and thawed (locked too), 3 those on layers that are not locked (off or frozen
        /// too), 4 all of them. -4, the default, adds nothing.
        /// Kept by the presenter, not in the drawing, as AutoCAD keeps it in the registry; the variable ANNOAUTOSCALE sets it.
        /// </summary>
        public int AnnoAutoScale { get; set; } = -4;

        /// <summary>
        /// Gets or sets SELECTIONANNODISPLAY, as AutoCAD 2021's: 1 displays faded alternate scale representations when an
        /// annotative object is selected, 0 shows only the current scale representation. Default 1; kept by the app (registry).
        /// </summary>
        public int SelectionAnnoDisplay { get; set; } = 1;

        /// <summary>
        /// Fallback Model Space <c>ANNOALLVISIBLE</c> value for drawings without <c>AcDbVariableDictionary</c>
        /// (such as R12 DXF files); defaults to <c>true</c>.
        /// </summary>
        internal bool FallbackModelAnnoAllVisible { get; set; } = true;

        /// <summary>Gets the underlying DXF edit counter for render-cache invalidation.</summary>
        internal int DisplayEditCount => EditCountOf(Database);

        /// <summary>
        /// Gets how many changes a drawing's records have had, which only grows: what is worked out of a drawing (a render, the
        /// pictures of its blocks) is still right while this is what it was.
        /// </summary>
        /// <param name="database">The drawing; null for none.</param>
        /// <returns>The count; 0 for no drawing.</returns>
        internal static int EditCountOf(DxfDatabase database) => database?.File.EditCount ?? 0;

        /// <summary>
        /// Gets the objects a pick takes with PICKSTYLE: those given, then (when bit 1 is set) the other eligible members of
        /// each selectable group any of them is in, and (when bit 2 is set) the eligible boundary objects of any associative
        /// hatch among them, in ordinal order of their handles. Members or boundaries on globally frozen or viewport-frozen
        /// layers or in another space are left out. Either way a viewport clipped by an entity is taken with it, and the entity
        /// with its viewport (<see cref="CadViewportClips.WithPartners"/>).
        /// </summary>
        /// <param name="handles">The handles picked.</param>
        /// <returns>The handles with the members of their groups and associative hatch boundaries, each once.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the handles are null.</exception>
        public IReadOnlyList<string> WithGroups(IEnumerable<string> handles) => WithGroups(handles, out _);

        /// <summary>
        /// Expands <paramref name="handles"/> according to <see cref="PickStyle"/> (bit 1: selectable groups, bit 2: associative
        /// hatch boundaries) and reports how many distinct selectable groups were matched.
        /// </summary>
        internal IReadOnlyList<string> WithGroups(IEnumerable<string> handles, out int groupCount)
        {
            if (handles == null)
            {
                throw new ArgumentNullException(nameof(handles));
            }

            groupCount = 0;

            // A viewport clipped by an entity and the entity are one object to a pick, whatever PICKSTYLE says.
            var given = new List<string>(CadViewportClips.WithPartners(this, handles));
            bool expandGroups = (PickStyle & 1) != 0;
            bool expandHatches = (PickStyle & 2) != 0;

            if ((!expandGroups && !expandHatches) || given.Count == 0)
            {
                return given;
            }

            CadSpace targetSpace = FindSpace(given[0]) ?? WorkingSpace;
            ISet<string> viewportFrozen = CadViewportSnap.FrozenIn(ActiveViewport);
            var taken = new HashSet<string>(given, StringComparer.OrdinalIgnoreCase);
            var added = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);

            if (expandGroups)
            {
                IndexSelectableGroups();
                var hit = new HashSet<string[]>();

                foreach (string handle in given)
                {
                    for (
                        int link = _groupOf.TryGetValue(handle, out int last) ? last : -1;
                        link >= 0;
                        link = _groupLinks[link].Value
                    )
                    {
                        string[] members = _groupLinks[link].Key;

                        if (!hit.Add(members))
                        {
                            continue;
                        }

                        foreach (string member in members)
                        {
                            if (!taken.Contains(member) && IsExpandableCandidate(member, targetSpace, viewportFrozen))
                            {
                                added.Add(member);
                            }
                        }
                    }
                }

                groupCount = hit.Count;
            }

            if (expandHatches)
            {
                var toInspect = new List<string>(given);
                toInspect.AddRange(added);

                foreach (string handle in toInspect)
                {
                    if (!(FindEntity(handle) is DxfHatch hatch) || hatch.IsErased || !hatch.Associative)
                    {
                        continue;
                    }

                    for (int i = 0; i < hatch.NumberOfLoops; i++)
                    {
                        foreach (DxfEntity boundary in hatch.GetAssociatedObjectsAt(i))
                        {
                            if (
                                boundary != null
                                && boundary.Handle != null
                                && !taken.Contains(boundary.Handle)
                                && IsExpandableCandidate(boundary.Handle, targetSpace, viewportFrozen)
                            )
                            {
                                added.Add(boundary.Handle);
                            }
                        }
                    }
                }
            }

            given.AddRange(added);
            return given;
        }

        private bool IsExpandableCandidate(string handle, CadSpace targetSpace, ISet<string> viewportFrozen)
        {
            DxfEntity entity = FindEntity(handle);
            return entity != null
                && !entity.IsErased
                && ReferenceEquals(FindSpace(handle), targetSpace)
                && !IsLayerFrozenInWorkingSpace(entity.Layer, viewportFrozen);
        }

        /// <summary>Whether <paramref name="layer"/> is frozen globally or frozen in the active viewport.</summary>
        internal bool IsLayerFrozenInWorkingSpace(string layer, ISet<string> viewportFrozen = null)
        {
            if (string.IsNullOrEmpty(layer))
            {
                return false;
            }

            DxfLayerTable layers = Database.LayerTable;

            if (layers.Has(layer) && layers[layer].IsFrozen)
            {
                return true;
            }

            ISet<string> vp = viewportFrozen ?? CadViewportSnap.FrozenIn(ActiveViewport);
            return vp != null && vp.Contains(layer);
        }

        /// <summary>The handles of the objects a space shows something of, for those on a layer off that may show what they hold.</summary>
        internal HashSet<string> ShownHandles(CadSpace space) =>
            new HashSet<string>(
                GetDisplay(space).Items.Select(i => i.Handle).Where(h => h != null),
                StringComparer.Ordinal
            );

        /// <summary>
        /// The handle of the last selectable entity created in the working space (highest hex handle): skips paper viewport 1
        /// and entities on off, frozen or viewport-frozen layers, while keeping entities hidden via HIDEOBJECTS (group 60 = 1),
        /// matching AutoCAD 2021's <c>SELECT _L</c> and <c>(ssget "_L")</c>. Null when none qualifies. Reads the handles of the
        /// space in the order of their value, kept from one call to the next, so a drawing of 300 000 lines gives it at once
        /// after each entity made, where it walked every entity each time.
        /// </summary>
        internal string LastSelectableHandle()
        {
            HandleOrder order = HandleOrderOf(WorkingSpace.Block);

            if (order == null)
            {
                return null;
            }

            DxfLayerTable layers = Database.LayerTable;
            ISet<string> viewportFrozen = CadViewportSnap.FrozenIn(ActiveViewport);

            // The handles the space shows, gathered once and only where an object on a layer off has to be asked about.
            HashSet<string> shown = null;

            for (int i = order.Entries.Count - 1; i >= 0; i--)
            {
                DxfItem item = order.Entries[i].Item;

                if (item.IsRemoved)
                {
                    continue;
                }

                DxfEntity entity = DxfEntity.Of(item);

                if (
                    entity.IsErased
                    || string.IsNullOrEmpty(entity.Handle)
                    || (entity is DxfViewport viewport && viewport.Number == 1)
                    || CadTextBorders.IsBorder(entity)
                )
                {
                    continue;
                }

                string layer = entity.Layer;

                if (!string.IsNullOrEmpty(layer))
                {
                    if (layers.Has(layer) && (layers[layer].IsFrozen || layers[layer].IsOff))
                    {
                        // A block reference, a dimension, a table or a multileader on a layer off is taken where it shows what
                        // its block holds on other layers, as (ssget "_L") takes one in AutoCAD 2021.
                        bool holds =
                            entity is DxfBlockReference
                            || entity is DxfDimension
                            || entity is DxfTable
                            || entity is DxfMLeader;

                        if (layers[layer].IsFrozen || !holds)
                        {
                            continue;
                        }

                        shown = shown ?? ShownHandles(WorkingSpace);

                        if (!shown.Contains(entity.Handle))
                        {
                            continue;
                        }
                    }

                    if (viewportFrozen != null && viewportFrozen.Contains(layer))
                    {
                        continue;
                    }
                }

                return entity.Handle;
            }

            return null;
        }

        /// <summary>
        /// The entities of a space with a numeric handle, in the order of the handle, the earlier of two equal ones last (the
        /// one <see cref="LastSelectableHandle"/> takes). Entities added to the end of the space are put in as they come, and
        /// entities taken out stay in the list and are passed over by the one who reads it, so only a change of another kind
        /// (an entity put back in the middle, a mix of both) makes it again.
        /// </summary>
        private sealed class HandleOrder
        {
            internal DxfSpace Space { get; set; }

            internal int Version { get; set; }

            internal int Count { get; set; }

            internal DxfItem Tail { get; set; }

            internal bool HasColumns { get; set; }

            internal DxfFile File { get; set; }

            internal int FileEditCount { get; set; }

            internal int NextSequence { get; set; }

            internal List<Lisp.LispDrawing.BlockIndex.HandleEntry> Entries { get; set; }

            /// <summary>Puts an entity that was made after all the ones in the list in its place.</summary>
            internal void Add(DxfItem item)
            {
                if (
                    string.IsNullOrEmpty(item.Handle)
                    || !ulong.TryParse(
                        item.Handle,
                        System.Globalization.NumberStyles.HexNumber,
                        System.Globalization.CultureInfo.InvariantCulture,
                        out ulong value
                    )
                )
                {
                    NextSequence++;
                    return;
                }

                // Of equal values the later made is placed first, so the earlier is the one read last.
                int low = 0;
                int high = Entries.Count;

                while (low < high)
                {
                    int mid = low + ((high - low) >> 1);

                    if (Entries[mid].Handle < value)
                    {
                        low = mid + 1;
                    }
                    else
                    {
                        high = mid;
                    }
                }

                Entries.Insert(low, new Lisp.LispDrawing.BlockIndex.HandleEntry(value, NextSequence++, item));
            }
        }

        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<
            DxfBlockTableRecord,
            HandleOrder
        > HandleOrders = new System.Runtime.CompilerServices.ConditionalWeakTable<DxfBlockTableRecord, HandleOrder>();

        /// <summary>The handles of the entities of a block in the order of their value, kept up to date as entities are added to it or taken out; null where the block is in no file.</summary>
        private static HandleOrder HandleOrderOf(DxfBlockTableRecord block)
        {
            DxfSpace now = block.EntitySpace;

            if (now == null)
            {
                return null;
            }

            if (HandleOrders.TryGetValue(block, out HandleOrder kept) && ReferenceEquals(kept.Space, now))
            {
                bool columnsValid =
                    !kept.HasColumns || (kept.File != null && kept.FileEditCount == kept.File.EditCount);

                if (kept.Version == now.Version && kept.Count == now.Count && columnsValid)
                {
                    return kept;
                }

                int versions = now.Version - kept.Version;
                int added = now.Count - kept.Count;

                // Entities only added to the end, so that the one that was last still is where it was. The library gives no
                // signal for entities put back in the middle (DxfSpace.Reinsert puts a batch back for one change of version); one put
                // back before the last entity moves it, which the check of the tail catches, and a batch of more than one differs
                // in count from the change of version unless entities were also removed in the same interval (n put back = 2r + 1
                // with the tail unmoved), which no command is known to do.
                if (
                    !kept.HasColumns
                    && versions > 0
                    && versions == added
                    && (kept.Count == 0 || ReferenceEquals(now[kept.Count - 1], kept.Tail))
                )
                {
                    bool plain = true;

                    for (int i = kept.Count; i < now.Count && plain; i++)
                    {
                        plain = !(now[i].Type == "MTEXT" && DxfBlockTableRecord.ListsLinkedColumns(now[i]));
                    }

                    if (plain)
                    {
                        for (int i = kept.Count; i < now.Count; i++)
                        {
                            kept.Add(now[i]);
                        }

                        kept.Version = now.Version;
                        kept.Count = now.Count;
                        kept.Tail = now.Count > 0 ? now[now.Count - 1] : null;
                        return kept;
                    }
                }
                else if (!kept.HasColumns && versions > 0 && versions == -added)
                {
                    // Entities only taken out: they stay in the list, whoever reads it passes over a removed one.
                    kept.Version = now.Version;
                    kept.Count = now.Count;
                    kept.Tail = now.Count > 0 ? now[now.Count - 1] : null;
                    return kept;
                }
            }

            IReadOnlyList<DxfItem> items = block.WalkedItems(out DxfSpace space, out int version, out bool hasColumns);
            DxfFile file = items.Count > 0 ? items[0].File : null;
            var made = new HandleOrder
            {
                Space = space,
                Version = version,
                Count = now.Count,
                Tail = now.Count > 0 ? now[now.Count - 1] : null,
                HasColumns = hasColumns,
                File = file,
                FileEditCount = file?.EditCount ?? 0,
                Entries = new List<Lisp.LispDrawing.BlockIndex.HandleEntry>(items.Count),
            };

            for (int i = 0; i < items.Count; i++)
            {
                DxfItem item = items[i];
                ulong value = 0;

                if (
                    !string.IsNullOrEmpty(item.Handle)
                    && ulong.TryParse(
                        item.Handle,
                        System.Globalization.NumberStyles.HexNumber,
                        System.Globalization.CultureInfo.InvariantCulture,
                        out value
                    )
                )
                {
                    made.Entries.Add(new Lisp.LispDrawing.BlockIndex.HandleEntry(value, i, item));
                }
            }

            made.NextSequence = items.Count;
            made.Entries.Sort(
                (a, b) =>
                {
                    int byValue = a.Handle.CompareTo(b.Handle);
                    return byValue != 0 ? byValue : b.Index.CompareTo(a.Index);
                }
            );
            HandleOrders.Remove(block);
            HandleOrders.Add(block, made);
            return made;
        }

        // The selectable groups each object is in, as the drawing stood at the count of its changes: for each handle the last
        // of its links, each link the handles of a group's members and the handle's link before it, -1 for none. A drawing
        // changed or read again (an undo reads it again) makes them anew. They are emptied and filled again, not made again:
        // a dictionary and a list an object, made after each edit, took as long again as the walk of 1 000 groups.
        private readonly Dictionary<string, int> _groupOf = new Dictionary<string, int>(
            StringComparer.OrdinalIgnoreCase
        );
        private readonly List<KeyValuePair<string[], int>> _groupLinks = new List<KeyValuePair<string[], int>>();
        private DxfDatabase _groupsDatabase;
        private int _groupsEditCount;

        /// <summary>
        /// Fills the groups each object is in, which a pick then looks up, where each pick walked every group of the drawing.
        /// Made anew after any change of the drawing, never patched.
        /// </summary>
        private void IndexSelectableGroups()
        {
            int edits = EditCountOf(Database);

            if (ReferenceEquals(_groupsDatabase, Database) && _groupsEditCount == edits)
            {
                return;
            }

            _groupsDatabase = null;
            _groupOf.Clear();
            _groupLinks.Clear();

            foreach (DxfGroup group in Groups())
            {
                if (!group.Selectable)
                {
                    continue;
                }

                string[] members = MemberHandles(group);

                foreach (string member in members)
                {
                    int before = _groupOf.TryGetValue(member, out int last) ? last : -1;
                    _groupOf[member] = _groupLinks.Count;
                    _groupLinks.Add(new KeyValuePair<string[], int>(members, before));
                }
            }

            _groupsDatabase = Database;
            _groupsEditCount = edits;
        }

        // The entities a group's record lists that the drawing has, each once in its order, found by the document's own index
        // of handles. DxfGroup.GetAllEntityIds asks the library's, which first walks every block of the drawing: 450 ms for
        // 38 000 entities and 6 000 blocks at the first selection after a U.
        private string[] MemberHandles(DxfGroup group)
        {
            DxfFile file = Database.File;
            var members = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (DxfTypedValue value in file.ObjectGroupsOf(group.Item))
            {
                if (
                    value.TypeCode == 340
                    && !file.WasRemoved(value.Value)
                    && FindEntity(value.Value)?.Handle is string member
                    && seen.Add(member)
                )
                {
                    members.Add(member);
                }
            }

            return members.ToArray();
        }

        /// <summary>The groups of the drawing in the order of their dictionary; none where it has no ACAD_GROUP.</summary>
        internal List<DxfGroup> Groups()
        {
            var groups = new List<DxfGroup>();
            DxfDBDictionary dictionary = Database.GroupDictionary;

            if (dictionary == null)
            {
                return groups;
            }

            foreach (DxfDBDictionaryEntry entry in dictionary)
            {
                if (entry.Value is DxfGroup group && !group.IsErased)
                {
                    groups.Add(group);
                }
            }

            return groups;
        }
    }
}
