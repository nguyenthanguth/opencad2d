using System;
using System.Collections.Generic;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// An object of the drawing that is no entity of a space and that the object events tell of: a record of a table (a layer, a
    /// linetype, a text style, a dimension style, a user coordinate system, a view, a viewport, a block) or an entity inside a block
    /// definition.
    /// </summary>
    internal struct CadTableObject
    {
        /// <summary>The handle, as the drawing gives it.</summary>
        internal string Handle { get; set; }

        /// <summary>The table the record belongs to (<c>LAYER</c>, <c>BLOCK_RECORD</c>), or null for an entity inside a block.</summary>
        internal string Table { get; set; }

        /// <summary>The name of the record, or null for an entity inside a block.</summary>
        internal string Name { get; set; }

        /// <summary>The name of the block definition an entity is inside, or null for a record of a table.</summary>
        internal string Block { get; set; }

        /// <summary>The record, as the drawing held it when the object was read; null for an entity inside a block.</summary>
        internal DxfSymbolTableRecord Record { get; set; }

        /// <summary>The entity inside a block, as the drawing held it when the object was read; null for a record of a table.</summary>
        internal DxfEntity Entity { get; set; }
    }

    /// <summary>
    /// The table records and the entities inside block definitions of a drawing, by handle, kept between steps, and what a step of
    /// the drawing did to them: the objects <see cref="CadDocument.ObjectAppended"/> and <see cref="CadDocument.ObjectErased"/> tell
    /// of beside the entities of the spaces (AutoCAD 2021's <c>ObjectAppended</c> for a layer, a block record, the entities of a block).
    /// </summary>
    /// <remarks>
    /// A step that changes a table reads the symbol tables again (cheap: a few records) and the entities of only those blocks whose
    /// record is new or gone, or that a record of the step names (all of them where a record names none). The entities a step adds to or erases from a block with a record of
    /// their own (the Block Editor's) are folded in at once (<see cref="Fold"/>), so that a later step does not find them new.
    /// </remarks>
    internal sealed class CadTableIndex
    {
        // The records of the symbol tables, by handle, letter case ignored.
        private Dictionary<string, CadTableObject> _records = NewMap();

        // The entities of each block definition that is no layout, by the handle of the block record.
        private readonly Dictionary<string, Dictionary<string, CadTableObject>> _blocks = new Dictionary<
            string,
            Dictionary<string, CadTableObject>
        >(StringComparer.OrdinalIgnoreCase);

        private static Dictionary<string, CadTableObject> NewMap() =>
            new Dictionary<string, CadTableObject>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Reads every record of the tables of the drawing and every entity of its block definitions that are no layout.</summary>
        /// <param name="database">The drawing's database.</param>
        /// <returns>The index; records and entities with no handle are left out.</returns>
        internal static CadTableIndex Capture(DxfDatabase database)
        {
            var index = new CadTableIndex { _records = CaptureRecords(database) };

            foreach (DxfBlockTableRecord block in database.BlockTable)
            {
                if (!block.IsLayout && !string.IsNullOrEmpty(block.Handle))
                {
                    index._blocks[block.Handle] = CaptureBlock(block);
                }
            }

            return index;
        }

        private static Dictionary<string, CadTableObject> CaptureRecords(DxfDatabase database)
        {
            Dictionary<string, CadTableObject> map = NewMap();
            AddRecords(map, "LAYER", database.LayerTable);
            AddRecords(map, "LTYPE", database.LinetypeTable);
            AddRecords(map, "STYLE", database.TextStyleTable);
            AddRecords(map, "DIMSTYLE", database.DimStyleTable);
            AddRecords(map, "UCS", database.UcsTable);
            AddRecords(map, "VIEW", database.ViewTable);
            AddRecords(map, "VPORT", database.ViewportTable);
            AddRecords(map, "BLOCK_RECORD", database.BlockTable);
            return map;
        }

        private static Dictionary<string, CadTableObject> CaptureBlock(DxfBlockTableRecord block)
        {
            Dictionary<string, CadTableObject> map = NewMap();

            foreach (DxfEntity entity in block)
            {
                if (!string.IsNullOrEmpty(entity.Handle) && !entity.IsErased)
                {
                    map[entity.Handle] = new CadTableObject
                    {
                        Handle = entity.Handle,
                        Block = block.Name,
                        Entity = entity,
                    };
                }
            }

            return map;
        }

        private static void AddRecords(
            Dictionary<string, CadTableObject> map,
            string table,
            IEnumerable<DxfSymbolTableRecord> records
        )
        {
            if (records == null)
            {
                return;
            }

            foreach (DxfSymbolTableRecord record in records)
            {
                if (!string.IsNullOrEmpty(record.Handle))
                {
                    map[record.Handle] = new CadTableObject
                    {
                        Handle = record.Handle,
                        Table = table,
                        Name = record.Name,
                        Record = record,
                    };
                }
            }
        }

        // How the label of a change of a table starts where the change is known to touch the entities of no block definition: the layers
        // and what they hold, the styles, the views, the layouts, the groups and the settings kept beside them. Any other label may.
        private static readonly string[] NoBlockLabels =
        {
            "Layer",
            "New layer", // not translated: the name of an edit, read by programs
            "Delete layer", // not translated: the name of an edit, read by programs
            "Rename layer", // not translated: the name of an edit, read by programs
            "Merge layer", // not translated: the name of an edit, read by programs
            "Translate to layer", // not translated: the name of an edit, read by programs
            "Reconcile",
            "Transparency of", // not translated: the name of an edit, read by programs
            "Plot",
            "Lineweight of", // not translated: the name of an edit, read by programs
            "Linetype",
            "Material of", // not translated: the name of an edit, read by programs
            "VP Freeze", // not translated: the name of an edit, read by programs
            "New VP Freeze", // not translated: the name of an edit, read by programs
            "Remove VP", // not translated: the name of an edit, read by programs
            "Remove viewport overrides", // not translated: the name of an edit, read by programs
            "Import layer states", // not translated: the name of an edit, read by programs
            "Restore layer state", // not translated: the name of an edit, read by programs
            "Reload linetype", // not translated: the name of an edit, read by programs
            "Load linetype", // not translated: the name of an edit, read by programs
            "New linetype", // not translated: the name of an edit, read by programs
            "Rename linetype", // not translated: the name of an edit, read by programs
            "New text style", // not translated: the name of an edit, read by programs
            "Rename text style", // not translated: the name of an edit, read by programs
            "Text style", // not translated: the name of an edit, read by programs
            "New dimension style", // not translated: the name of an edit, read by programs
            "Rename dimension style", // not translated: the name of an edit, read by programs
            "New table style", // not translated: the name of an edit, read by programs
            "Rename table style", // not translated: the name of an edit, read by programs
            "Table style", // not translated: the name of an edit, read by programs
            "New multileader style", // not translated: the name of an edit, read by programs
            "Rename multileader style", // not translated: the name of an edit, read by programs
            "Multileader style", // not translated: the name of an edit, read by programs
            "Multiline styles", // not translated: the name of an edit, read by programs
            "New cell style", // not translated: the name of an edit, read by programs
            "Rename cell style", // not translated: the name of an edit, read by programs
            "View",
            "Rename view", // not translated: the name of an edit, read by programs
            "New layout", // not translated: the name of an edit, read by programs
            "Delete layout", // not translated: the name of an edit, read by programs
            "Rename layout", // not translated: the name of an edit, read by programs
            "Copy layout", // not translated: the name of an edit, read by programs
            "Reorder layouts", // not translated: the name of an edit, read by programs
            "Layout template", // not translated: the name of an edit, read by programs
            "Group",
            "Ungroup",
            "Draw order", // not translated: the name of an edit, read by programs
            "Data link", // not translated: the name of an edit, read by programs
            "SetByLayer",
        };

        /// <summary>Whether a change of a table with this label is known to touch the entities of no block definition.</summary>
        private static bool TouchesNoBlock(string label)
        {
            if (label == null)
            {
                return false;
            }

            foreach (string start in NoBlockLabels)
            {
                if (label.StartsWith(start, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Notes an entity a step added to or took out of a block definition (the Block Editor's edits), so that the next step that
        /// changes a table does not find it new or gone.
        /// </summary>
        /// <param name="blockHandle">The handle of the block record.</param>
        /// <param name="handle">The handle of the entity.</param>
        /// <param name="there">Whether the entity is in the block after the step.</param>
        /// <param name="entity">The entity, where it is there and found.</param>
        /// <param name="blockName">The name of the block.</param>
        internal void Fold(string blockHandle, string handle, bool there, DxfEntity entity, string blockName)
        {
            if (!_blocks.TryGetValue(blockHandle, out Dictionary<string, CadTableObject> entities))
            {
                return;
            }

            if (there)
            {
                entities[handle] = new CadTableObject
                {
                    Handle = handle,
                    Block = blockName,
                    Entity = entity,
                };
            }
            else
            {
                entities.Remove(handle);
            }
        }

        /// <summary>
        /// What a step that changed a table did to the table records and to the entities of the blocks it changed, and makes the
        /// index as the drawing is now: those there after and not before are <c>appended</c> after an edit and <c>unerased</c> after
        /// an undo, a redo or a rollback; those there before and not after are <c>erased</c>. One there both times is not told (a
        /// layer given a colour is a change of a record the object events do not follow).
        /// </summary>
        /// <param name="kind">What made the change.</param>
        /// <param name="database">The drawing's database, as it is after the step.</param>
        /// <param name="records">The records of the step; the blocks they name are read again.</param>
        /// <returns>What happened, unordered.</returns>
        internal List<KeyValuePair<CadObjectChange, CadTableObject>> Update(
            CadChangeKind kind,
            DxfDatabase database,
            IReadOnlyList<CadEditRecord> records
        )
        {
            var result = new List<KeyValuePair<CadObjectChange, CadTableObject>>();
            CadObjectChange added = kind == CadChangeKind.Edit ? CadObjectChange.Appended : CadObjectChange.Unerased;
            Dictionary<string, CadTableObject> before = _records;
            Dictionary<string, CadTableObject> after = CaptureRecords(database);
            var walk = new List<DxfBlockTableRecord>();
            var walked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (KeyValuePair<string, CadTableObject> now in after)
            {
                if (!before.ContainsKey(now.Key))
                {
                    result.Add(new KeyValuePair<CadObjectChange, CadTableObject>(added, now.Value));
                }
            }

            foreach (KeyValuePair<string, CadTableObject> was in before)
            {
                if (!after.ContainsKey(was.Key))
                {
                    result.Add(new KeyValuePair<CadObjectChange, CadTableObject>(CadObjectChange.Erased, was.Value));

                    // A block gone takes its entities with it.
                    if (was.Value.Table == "BLOCK_RECORD" && _blocks.TryGetValue(was.Key, out var gone))
                    {
                        foreach (CadTableObject entity in gone.Values)
                        {
                            result.Add(
                                new KeyValuePair<CadObjectChange, CadTableObject>(CadObjectChange.Erased, entity)
                            );
                        }

                        _blocks.Remove(was.Key);
                    }
                }
            }

            _records = after;

            // The blocks to read: new ones, and those a record of the step names (a redefinition, a rename).
            foreach (DxfBlockTableRecord block in database.BlockTable)
            {
                if (!block.IsLayout && !string.IsNullOrEmpty(block.Handle) && !_blocks.ContainsKey(block.Handle))
                {
                    walk.Add(block);
                    walked.Add(block.Handle);
                }
            }

            bool unnamed = false;

            // A record that names a block (by its new or its old value, whatever it calls the change) has that block read again; one that
            // names none, or a list of them (AUDIT, XBIND, an xref bound or reloaded), has every block read again, unless the change is of
            // a kind known to touch no block (a layer, a style, a view, a layout).
            foreach (CadEditRecord record in records)
            {
                if (record.Kind != CadEditRecordKind.TableChanged || TouchesNoBlock(record.Property))
                {
                    continue;
                }

                bool named = false;

                foreach (string name in new[] { record.NewValue, record.OldValue })
                {
                    if (name == null || !database.BlockTable.Has(name))
                    {
                        continue;
                    }

                    named = true;
                    DxfBlockTableRecord block = database.BlockTable[name] as DxfBlockTableRecord;

                    if (
                        block != null
                        && !block.IsLayout
                        && !string.IsNullOrEmpty(block.Handle)
                        && walked.Add(block.Handle)
                    )
                    {
                        walk.Add(block);
                    }
                }

                unnamed |= !named;
            }

            if (unnamed)
            {
                foreach (DxfBlockTableRecord block in database.BlockTable)
                {
                    if (!block.IsLayout && !string.IsNullOrEmpty(block.Handle) && walked.Add(block.Handle))
                    {
                        walk.Add(block);
                    }
                }
            }

            foreach (DxfBlockTableRecord block in walk)
            {
                Dictionary<string, CadTableObject> now = CaptureBlock(block);
                _blocks.TryGetValue(block.Handle, out Dictionary<string, CadTableObject> was);

                foreach (KeyValuePair<string, CadTableObject> entity in now)
                {
                    if (was == null || !was.ContainsKey(entity.Key))
                    {
                        result.Add(new KeyValuePair<CadObjectChange, CadTableObject>(added, entity.Value));
                    }
                }

                if (was != null)
                {
                    foreach (KeyValuePair<string, CadTableObject> entity in was)
                    {
                        if (!now.ContainsKey(entity.Key))
                        {
                            result.Add(
                                new KeyValuePair<CadObjectChange, CadTableObject>(CadObjectChange.Erased, entity.Value)
                            );
                        }
                    }
                }

                _blocks[block.Handle] = now;
            }

            return result;
        }
    }
}
