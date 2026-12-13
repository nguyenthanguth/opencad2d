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
    /// The table records and the entities inside block definitions of a drawing, by handle, and what a step of the drawing did to
    /// them: the objects <see cref="CadDocument.ObjectAppended"/> and <see cref="CadDocument.ObjectErased"/> tell of beside the entities
    /// of the spaces (AutoCAD 2021's <c>ObjectAppended</c> for a layer, a block record, the entities of a block).
    /// </summary>
    internal static class CadTableObjects
    {
        /// <summary>
        /// Reads every record of the tables of the drawing and every entity of its block definitions (a layout's block and the
        /// two spaces are left out: their entities are what the records of the edits tell of).
        /// </summary>
        /// <param name="database">The drawing's database.</param>
        /// <returns>The objects by handle, letter case ignored; records and entities with no handle are left out.</returns>
        internal static Dictionary<string, CadTableObject> Capture(DxfDatabase database)
        {
            var index = new Dictionary<string, CadTableObject>(StringComparer.OrdinalIgnoreCase);
            AddRecords(index, "LAYER", database.LayerTable);
            AddRecords(index, "LTYPE", database.LinetypeTable);
            AddRecords(index, "STYLE", database.TextStyleTable);
            AddRecords(index, "DIMSTYLE", database.DimStyleTable);
            AddRecords(index, "UCS", database.UcsTable);
            AddRecords(index, "VIEW", database.ViewTable);
            AddRecords(index, "VPORT", database.ViewportTable);
            AddRecords(index, "BLOCK_RECORD", database.BlockTable);

            foreach (DxfBlockTableRecord block in database.BlockTable)
            {
                if (block.IsLayout)
                {
                    continue;
                }

                foreach (DxfEntity entity in block)
                {
                    if (!string.IsNullOrEmpty(entity.Handle) && !entity.IsErased)
                    {
                        index[entity.Handle] = new CadTableObject
                        {
                            Handle = entity.Handle,
                            Block = block.Name,
                            Entity = entity,
                        };
                    }
                }
            }

            return index;
        }

        private static void AddRecords(
            Dictionary<string, CadTableObject> index,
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
                    index[record.Handle] = new CadTableObject
                    {
                        Handle = record.Handle,
                        Table = table,
                        Name = record.Name,
                        Record = record,
                    };
                }
            }
        }

        /// <summary>
        /// What a step did to these objects: those there after and not before are <c>appended</c> after an edit and <c>unerased</c>
        /// after an undo, a redo or a rollback; those there before and not after are <c>erased</c>. One there both times is not told
        /// (a layer given a colour is a change of a record the object events do not follow).
        /// </summary>
        /// <param name="kind">What made the change.</param>
        /// <param name="before">The objects before the step.</param>
        /// <param name="after">The objects after it.</param>
        /// <returns>What happened, unordered.</returns>
        internal static List<KeyValuePair<CadObjectChange, CadTableObject>> Diff(
            CadChangeKind kind,
            Dictionary<string, CadTableObject> before,
            Dictionary<string, CadTableObject> after
        )
        {
            var result = new List<KeyValuePair<CadObjectChange, CadTableObject>>();

            foreach (KeyValuePair<string, CadTableObject> now in after)
            {
                if (!before.ContainsKey(now.Key))
                {
                    result.Add(
                        new KeyValuePair<CadObjectChange, CadTableObject>(
                            kind == CadChangeKind.Edit ? CadObjectChange.Appended : CadObjectChange.Unerased,
                            now.Value
                        )
                    );
                }
            }

            foreach (KeyValuePair<string, CadTableObject> was in before)
            {
                if (!after.ContainsKey(was.Key))
                {
                    result.Add(new KeyValuePair<CadObjectChange, CadTableObject>(CadObjectChange.Erased, was.Value));
                }
            }

            return result;
        }
    }
}
