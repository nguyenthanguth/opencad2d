using System;
using OpenCAD2D.Geometry;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>What a deep clone is told, as AutoCAD's <c>IdMappingEventArgs</c>.</summary>
    public sealed class IdMappingEventArgs : EventArgs
    {
        internal IdMappingEventArgs(IdMapping mapping) => IdMapping = mapping;

        /// <summary>Gets the pairs of what is copied and its copies; none before the copies are made.</summary>
        public IdMapping IdMapping { get; }
    }

    /// <summary>What an insert that begins is told, as AutoCAD's <c>BeginInsertEventArgs</c>.</summary>
    public sealed class BeginInsertEventArgs : EventArgs
    {
        private readonly Func<Database> _read;
        private Database _from;

        internal BeginInsertEventArgs(Func<Database> from) => _read = from;

        /// <summary>
        /// Gets the drawing inserted: the one given to <c>Insert</c>, or the file a command brings in, read when first asked;
        /// null for the objects of the Clipboard.
        /// </summary>
        public Database From => _from ??= _read?.Invoke();
    }

    /// <summary>What the wblock of a block is told, as AutoCAD's <c>BeginWblockBlockEventArgs</c>.</summary>
    public sealed class BeginWblockBlockEventArgs : EventArgs
    {
        internal BeginWblockBlockEventArgs(Database from, ObjectId blockId)
        {
            From = from;
            BlockId = blockId;
        }

        /// <summary>Gets the drawing written from.</summary>
        public Database From { get; }

        /// <summary>Gets the block written.</summary>
        public ObjectId BlockId { get; }
    }

    /// <summary>What the wblock of a whole drawing is told, as AutoCAD's <c>BeginWblockEntireDatabaseEventArgs</c>.</summary>
    public sealed class BeginWblockEntireDatabaseEventArgs : EventArgs
    {
        internal BeginWblockEntireDatabaseEventArgs(Database from) => From = from;

        /// <summary>Gets the drawing written from.</summary>
        public Database From { get; }
    }

    /// <summary>What the wblock of objects into a drawing is told, as AutoCAD's <c>BeginWblockObjectsEventArgs</c>.</summary>
    public sealed class BeginWblockObjectsEventArgs : EventArgs
    {
        internal BeginWblockObjectsEventArgs(Database from, IdMapping mapping)
        {
            From = from;
            IdMapping = mapping;
        }

        /// <summary>Gets the drawing written from.</summary>
        public Database From { get; }

        /// <summary>Gets the pairs of the objects and their copies, filled as they are made.</summary>
        public IdMapping IdMapping { get; }
    }

    /// <summary>What the wblock of selected objects is told, as AutoCAD's <c>BeginWblockSelectedObjectsEventArgs</c>.</summary>
    public sealed class BeginWblockSelectedObjectsEventArgs : EventArgs
    {
        internal BeginWblockSelectedObjectsEventArgs(Database from, Point3d insertionPoint)
        {
            From = from;
            InsertionPoint = insertionPoint;
        }

        /// <summary>Gets the drawing written from.</summary>
        public Database From { get; }

        /// <summary>Gets the point that becomes the origin of the drawing written.</summary>
        public Point3d InsertionPoint { get; }
    }

    /// <summary>What the start of a wblock is told, as AutoCAD's <c>WblockNoticeEventArgs</c>.</summary>
    public sealed class WblockNoticeEventArgs : EventArgs
    {
        internal WblockNoticeEventArgs(Database to) => To = to;

        /// <summary>Gets the drawing, as AutoCAD 2021 gives it: the one written from.</summary>
        public Database To { get; }
    }

    /// <summary>What an external reference being attached or reloaded is told, as AutoCAD's <c>XrefBeginOperationEventArgs</c>.</summary>
    public sealed class XrefBeginOperationEventArgs : EventArgs
    {
        private readonly Func<Database> _read;
        private Database _from;

        internal XrefBeginOperationEventArgs(string fileName, Func<Database> from)
        {
            FileName = fileName;
            _read = from;
        }

        /// <summary>Gets the file of the reference.</summary>
        public string FileName { get; }

        /// <summary>Gets the drawing of the file, read when first asked; null where no file is named.</summary>
        public Database From => _from ??= _read?.Invoke();
    }

    /// <summary>What a record of a reference taken for one of the drawing's is told, as AutoCAD's <c>XrefRedirectedEventArgs</c>.</summary>
    public sealed class XrefRedirectedEventArgs : EventArgs
    {
        internal XrefRedirectedEventArgs(ObjectId oldId, ObjectId newId)
        {
            OldId = oldId;
            NewId = newId;
        }

        /// <summary>Gets the record of the reference.</summary>
        public ObjectId OldId { get; }

        /// <summary>Gets the record of the drawing it is taken for.</summary>
        public ObjectId NewId { get; }
    }

    /// <summary>What an operation of XREF is told, as AutoCAD's <c>XrefSubCommandEventArgs</c>.</summary>
    public class XrefSubCommandEventArgs : EventArgs
    {
        internal XrefSubCommandEventArgs(
            XrefOperation operation,
            ObjectIdCollection ids,
            string[] names,
            string[] paths
        )
        {
            xrefOp = operation;
            btrIds = ids;
            btrNames = names;
            this.paths = paths;
        }

        /// <summary>Gets the operation.</summary>
        public XrefOperation xrefOp { get; }

        /// <summary>Gets the blocks of the references that are in the drawing as the operation starts.</summary>
        public ObjectIdCollection btrIds { get; }

        /// <summary>Gets the names of the references' blocks.</summary>
        public string[] btrNames { get; }

        /// <summary>Gets the paths of their drawings.</summary>
        public string[] paths { get; }
    }

    /// <summary>What an operation of XREF that starts is told, as AutoCAD's <c>XrefVetoableSubCommandEventArgs</c>.</summary>
    public sealed class XrefVetoableSubCommandEventArgs : XrefSubCommandEventArgs
    {
        internal XrefVetoableSubCommandEventArgs(
            XrefOperation operation,
            ObjectIdCollection ids,
            string[] names,
            string[] paths
        )
            : base(operation, ids, names, paths) { }

        /// <summary>Gets or sets whether a handler asks the operation to stop, which OpenCAD2D does not do.</summary>
        public bool abortOp { get; set; }
    }

    /// <summary>What a variable that is about to change is told of a drawing, as AutoCAD's <c>SystemVariableChangingEventArgs</c>.</summary>
    public sealed class SystemVariableChangingEventArgs : EventArgs
    {
        internal SystemVariableChangingEventArgs(string name) => Name = name;

        /// <summary>Gets the variable's name, in capitals.</summary>
        public string Name { get; }
    }

    /// <summary>What a variable that changed is told of a drawing, as AutoCAD's <c>SystemVariableChangedEventArgs</c>.</summary>
    public sealed class SystemVariableChangedEventArgs : EventArgs
    {
        internal SystemVariableChangedEventArgs(string name, bool changed)
        {
            Name = name;
            Changed = changed;
        }

        /// <summary>Gets the variable's name, in capitals.</summary>
        public string Name { get; }

        /// <summary>Gets whether it has another value.</summary>
        public bool Changed { get; }
    }

    /// <summary>Handles a deep clone event.</summary>
    /// <param name="sender">The drawing.</param>
    /// <param name="e">The pairs.</param>
    public delegate void IdMappingEventHandler(object sender, IdMappingEventArgs e);

    /// <summary>Handles the start of an insert.</summary>
    /// <param name="sender">The drawing.</param>
    /// <param name="e">What is inserted.</param>
    public delegate void BeginInsertEventHandler(object sender, BeginInsertEventArgs e);

    /// <summary>Handles the wblock of a block.</summary>
    /// <param name="sender">The drawing.</param>
    /// <param name="e">The block.</param>
    public delegate void BeginWblockBlockEventHandler(object sender, BeginWblockBlockEventArgs e);

    /// <summary>Handles the wblock of a whole drawing.</summary>
    /// <param name="sender">The drawing.</param>
    /// <param name="e">The drawing written from.</param>
    public delegate void BeginWblockEntireDatabaseEventHandler(object sender, BeginWblockEntireDatabaseEventArgs e);

    /// <summary>Handles the wblock of objects into a drawing.</summary>
    /// <param name="sender">The drawing.</param>
    /// <param name="e">The drawing and the pairs.</param>
    public delegate void BeginWblockObjectsEventHandler(object sender, BeginWblockObjectsEventArgs e);

    /// <summary>Handles the wblock of selected objects.</summary>
    /// <param name="sender">The drawing.</param>
    /// <param name="e">The drawing and the point.</param>
    public delegate void BeginWblockSelectedObjectsEventHandler(object sender, BeginWblockSelectedObjectsEventArgs e);

    /// <summary>Handles the start of a wblock.</summary>
    /// <param name="sender">The drawing.</param>
    /// <param name="e">The drawing written to.</param>
    public delegate void WblockNoticeEventHandler(object sender, WblockNoticeEventArgs e);

    /// <summary>Handles an external reference being attached or reloaded.</summary>
    /// <param name="sender">The drawing.</param>
    /// <param name="e">The file.</param>
    public delegate void XrefBeginOperationEventHandler(object sender, XrefBeginOperationEventArgs e);

    /// <summary>Handles a record of a reference taken for one of the drawing's.</summary>
    /// <param name="sender">The drawing.</param>
    /// <param name="e">The two records.</param>
    public delegate void XrefRedirectedEventHandler(object sender, XrefRedirectedEventArgs e);

    /// <summary>Handles the start of an operation of XREF.</summary>
    /// <param name="sender">The drawing.</param>
    /// <param name="e">The operation.</param>
    public delegate void XrefSubCommandStartEventHandler(object sender, XrefVetoableSubCommandEventArgs e);

    /// <summary>Handles the end of an operation of XREF.</summary>
    /// <param name="sender">The drawing.</param>
    /// <param name="e">The operation.</param>
    public delegate void XrefSubCommandEndEventHandler(object sender, XrefSubCommandEventArgs e);

    /// <summary>Handles an operation of XREF that did nothing.</summary>
    /// <param name="sender">The drawing.</param>
    /// <param name="e">The operation.</param>
    public delegate void XrefSubCommandAbortedEventHandler(object sender, XrefSubCommandEventArgs e);

    /// <summary>Handles a variable of a drawing that is about to change.</summary>
    /// <param name="sender">The drawing.</param>
    /// <param name="e">The variable.</param>
    public delegate void SystemVariableChangingEventHandler(object sender, SystemVariableChangingEventArgs e);

    /// <summary>Handles a variable of a drawing that changed.</summary>
    /// <param name="sender">The drawing.</param>
    /// <param name="e">The variable.</param>
    public delegate void SystemVariableChangedEventHandler(object sender, SystemVariableChangedEventArgs e);
}
