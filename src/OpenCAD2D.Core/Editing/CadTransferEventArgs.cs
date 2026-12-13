using System;
using System.Collections.Generic;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// What the deep clone events of <see cref="CadDocument"/> tell: the objects copied and, once they exist, the copies, as
    /// AutoCAD 2021's <c>IdMappingEventArgs</c> tell it with an <c>IdMapping</c>. A drawing is deep cloned where COPY, MIRROR,
    /// ROTATE or SCALE keep the originals, -BLOCK, -WBLOCK, COPYCLIP, PASTECLIP, -INSERT of a file, and an external reference
    /// is attached, reloaded or bound.
    /// </summary>
    public sealed class CadIdMappingEventArgs : EventArgs
    {
        internal CadIdMappingEventArgs(IReadOnlyList<string> sourceHandles, IReadOnlyList<string> cloneHandles)
        {
            SourceHandles = sourceHandles ?? Array.Empty<string>();
            CloneHandles = cloneHandles ?? Array.Empty<string>();
        }

        /// <summary>
        /// Gets the handles of the objects copied, in the order they were taken; empty where the copy is of a whole drawing or of a
        /// file (an INSERT of a file, an external reference), whose objects have no handle in this drawing before they are copied.
        /// </summary>
        public IReadOnlyList<string> SourceHandles { get; }

        /// <summary>
        /// Gets the handles of what the copy added to this drawing, in the order it added them: the copies of <see cref="SourceHandles"/>
        /// and whatever comes with them. Empty before the copies exist (<see cref="CadDocument.BeginDeepClone"/>), and where the copy
        /// is made in another drawing (-WBLOCK, COPYCLIP), which has handles of its own.
        /// </summary>
        public IReadOnlyList<string> CloneHandles { get; }
    }

    /// <summary>
    /// What the insert events of <see cref="CadDocument"/> tell: the block made or redefined by bringing in a drawing's file or the
    /// objects of the Clipboard, as AutoCAD 2021's <c>Database.BeginInsert</c> and <c>InsertEnded</c> do.
    /// </summary>
    public sealed class CadInsertEventArgs : EventArgs
    {
        internal CadInsertEventArgs(string blockName, string fileName)
        {
            BlockName = blockName;
            FileName = fileName;
        }

        /// <summary>Gets the name of the block the drawing's own block table gets: <c>grid</c> for -INSERT of <c>grid.dxf</c>; null for the Clipboard's objects pasted as themselves.</summary>
        public string BlockName { get; }

        /// <summary>Gets the path of the file that is brought in, as the command opened it (the extension given where it had none); null for the Clipboard.</summary>
        public string FileName { get; }
    }

    /// <summary>
    /// What the wblock events of <see cref="CadDocument"/> tell: what is written out as a drawing of its own (-WBLOCK, WBLOCK, EXPORT
    /// of a block, and COPYCLIP, which writes the objects to the Clipboard), as AutoCAD 2021's <c>BeginWblockBlock</c>,
    /// <c>BeginWblockSelectedObjects</c>, <c>BeginWblockEntireDatabase</c> and <c>WblockEnded</c> do.
    /// </summary>
    public sealed class CadWblockEventArgs : EventArgs
    {
        internal CadWblockEventArgs(
            string fileName,
            string blockName,
            IReadOnlyList<string> handles,
            GeoPoint3 basePoint
        )
        {
            FileName = fileName;
            BlockName = blockName;
            Handles = handles ?? Array.Empty<string>();
            BasePoint = basePoint;
        }

        /// <summary>Gets the path of the file written, as the command was given it; null for COPYCLIP.</summary>
        public string FileName { get; }

        /// <summary>Gets the name of the block written (<see cref="CadDocument.BeginWblockBlock"/>); null for objects or the whole drawing.</summary>
        public string BlockName { get; }

        /// <summary>Gets the handles of the objects written (<see cref="CadDocument.BeginWblockSelectedObjects"/>), in the order they were selected; empty for a block or the whole drawing.</summary>
        public IReadOnlyList<string> Handles { get; }

        /// <summary>Gets the point that becomes the origin of the drawing written: the base point given for objects (COPYBASE's, and the origin for COPYCLIP, which takes the lower left corner of the objects), the block's own base point for a block, the origin for the whole drawing.</summary>
        public GeoPoint3 BasePoint { get; }
    }

    /// <summary>
    /// What the external reference events of <see cref="CadDocument"/> tell about one reference being attached or reloaded, as
    /// AutoCAD 2021's <c>XrefBeginOperationEventArgs</c> do.
    /// </summary>
    public sealed class CadXrefEventArgs : EventArgs
    {
        internal CadXrefEventArgs(string name, string fileName)
        {
            Name = name;
            FileName = fileName;
        }

        /// <summary>Gets the name of the reference's block: <c>grid</c>.</summary>
        public string Name { get; }

        /// <summary>Gets the path of the drawing it shows: the file typed (as a full path where it could be made one) for an attach, the path the reference saves for a reload.</summary>
        public string FileName { get; }
    }

    /// <summary>The operations of -XREF, as AutoCAD 2021's <c>XrefOperation</c> names them.</summary>
    public enum CadXrefOperation
    {
        /// <summary>An external reference attached (XATTACH, -XREF Attach).</summary>
        Attach,

        /// <summary>An external reference overlaid (-XREF Overlay, XATTACH set to Overlay).</summary>
        Overlay,

        /// <summary>External references detached (-XREF Detach).</summary>
        Detach,

        /// <summary>External references read from their files again (-XREF Reload).</summary>
        Reload,

        /// <summary>External references unloaded (-XREF Unload).</summary>
        Unload,

        /// <summary>External references bound into the drawing (-XREF Bind).</summary>
        Bind,

        /// <summary>The saved path of an external reference edited (-XREF Path).</summary>
        Path,
    }

    /// <summary>
    /// What <see cref="CadDocument.XrefSubCommandStart"/>, <see cref="CadDocument.XrefSubCommandEnd"/> and
    /// <see cref="CadDocument.XrefSubCommandAborted"/> tell: which of the -XREF operations runs and on which references, as
    /// AutoCAD 2021's <c>XrefSubCommandEventArgs</c> do.
    /// </summary>
    public sealed class CadXrefSubCommandEventArgs : EventArgs
    {
        internal CadXrefSubCommandEventArgs(
            CadXrefOperation operation,
            IReadOnlyList<string> names,
            IReadOnlyList<string> paths
        )
        {
            Operation = operation;
            Names = names ?? Array.Empty<string>();
            Paths = paths ?? Array.Empty<string>();
        }

        /// <summary>Gets the operation.</summary>
        public CadXrefOperation Operation { get; }

        /// <summary>Gets the names of the references' blocks, in the order they are acted on: one for an attach, those the typed names matched for the others.</summary>
        public IReadOnlyList<string> Names { get; }

        /// <summary>Gets the paths of their drawings, each as the reference saves it, in the order of <see cref="Names"/>; for an attach the full path of the file typed.</summary>
        public IReadOnlyList<string> Paths { get; }
    }
}
