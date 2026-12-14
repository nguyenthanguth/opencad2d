using System;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// What <see cref="CadDocument.ObjectAppended"/> and <see cref="CadDocument.ObjectModified"/> tell: the entity the step of
    /// the drawing touched, as AutoCAD 2021's <c>ObjectEventArgs</c> do, and why the drawing changed.
    /// </summary>
    public class CadObjectEventArgs : EventArgs
    {
        private readonly CadDocument _document;
        private readonly bool _erased;
        private readonly CadTableObject? _table;
        private DxfEntity _entity;
        private bool _found;

        internal CadObjectEventArgs(
            CadDocument document,
            string handle,
            CadChangeKind cause,
            bool erased,
            CadTableObject? table
        )
        {
            _document = document;
            _erased = erased;
            _table = table;
            Handle = handle;
            Cause = cause;
        }

        /// <summary>Gets the handle of the entity, as the records of the step spell it: <c>2F</c>.</summary>
        public string Handle { get; }

        /// <summary>
        /// Gets what made the drawing change: <see cref="CadChangeKind.Edit"/> for a command or an edit of a program,
        /// <see cref="CadChangeKind.Undo"/> and <see cref="CadChangeKind.Redo"/> for U and REDO, and
        /// <see cref="CadChangeKind.Rollback"/> for a step taken back before it was ended (the Undo option inside OFFSET, TRIM or
        /// FILLET, a command that failed, BCLOSE discarding what the Block Editor drew; the Undo option inside LINE erases the
        /// segment as an edit).
        /// </summary>
        public CadChangeKind Cause { get; }

        /// <summary>
        /// Gets the entity, looked for the first time this is read: the entity as the drawing holds it now for an object appended,
        /// modified or brought back; for an object erased, the erased object (<c>IsErased</c>) where the drawing
        /// still holds it (after an erase, not after U, which reads the drawing again). It is null where the drawing no longer holds
        /// the entity. For an entity inside a block definition (<see cref="Block"/> is set) it is the entity the step put there, and
        /// null for one it took out; for a table record (<see cref="Table"/> is set) it is always null. Read it in the handler and do not keep it: an undo or a redo
        /// gives new objects, and writing to it from the handler is not supported (a handler may not edit the drawing).
        /// </summary>
        public DxfEntity Entity
        {
            get
            {
                if (!_found)
                {
                    _found = true;

                    if (_table != null)
                    {
                        _entity = _erased ? null : _table.Value.Entity;
                    }
                    else if (_erased)
                    {
                        DxfEntity kept = _document.FindKept(Handle);
                        _entity = kept != null && kept.IsErased ? kept : null;
                    }
                    else
                    {
                        _entity = _document.FindEntity(Handle);
                    }
                }

                return _entity;
            }
        }

        /// <summary>
        /// Gets the table the record belongs to where the object is a record of a table of the drawing: <c>LAYER</c>, <c>LTYPE</c>,
        /// <c>STYLE</c>, <c>DIMSTYLE</c>, <c>UCS</c>, <c>VIEW</c>, <c>VPORT</c> or <c>BLOCK_RECORD</c>, as the DXF tables are named; null for
        /// an entity. A layer made by <c>-LAYER Make</c> raises <see cref="CadDocument.ObjectAppended"/> with <c>LAYER</c> and the layer's name.
        /// The drawing keeps no record of registered applications, so none is told.
        /// </summary>
        public string Table => _table?.Table;

        /// <summary>Gets the name of the record where <see cref="Table"/> is set (the layer's, the block's); null for an entity.</summary>
        public string Name => _table?.Name;

        /// <summary>
        /// Gets the name of the block definition the entity is inside, where the object is an entity of a block definition (what
        /// <c>-BLOCK</c> copied into the definition, or a file inserted gave it, or the Block Editor drew there); null for an entity of a space and for a record.
        /// </summary>
        public string Block => _table?.Block;
    }

    /// <summary>
    /// What <see cref="CadDocument.ObjectErased"/> tells: the entity as <see cref="CadObjectEventArgs"/> do, and whether it was
    /// erased or brought back, as AutoCAD 2021's <c>ObjectErasedEventArgs.Erased</c> says.
    /// </summary>
    public sealed class CadObjectErasedEventArgs : CadObjectEventArgs
    {
        internal CadObjectErasedEventArgs(
            CadDocument document,
            string handle,
            CadChangeKind cause,
            bool erased,
            CadTableObject? table
        )
            : base(document, handle, cause, erased, table)
        {
            Erased = erased;
        }

        /// <summary>
        /// Gets whether the entity was erased (true) or brought back (false): U of an ERASE, REDO of an add and the Undo option of
        /// an erase bring an entity back, as <c>objectUnErased</c> does for AutoLISP.
        /// </summary>
        public bool Erased { get; }
    }
}
