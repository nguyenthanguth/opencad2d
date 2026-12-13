using GeometryHelper.Dxf;

namespace OpenCAD2D.Remote
{
    /// <summary>
    /// A block of a drawing of a running OpenCAD2D with one page of its entities, as <see cref="CadRemoteDocument.GetBlock(string, int, int)"/> reads
    /// it: the block's definition and all its attribute definitions, and the entities of the page, so that a block of a hundred
    /// thousand entities is read 500 at a time.
    /// </summary>
    public sealed class CadRemoteBlockPage
    {
        internal CadRemoteBlockPage(
            DxfBlockTableRecord block,
            int total,
            int skip,
            DxfDatabase source = null,
            DxfBlockTableRecord dynamic = null
        )
        {
            Block = block;
            Total = total;
            Skip = skip;
            Source = source;
            Dynamic = dynamic;
        }

        internal DxfDatabase Source { get; }

        /// <summary>
        /// Gets the block, a copy in a small drawing of its own: its name, base point, units and flags, all its attribute
        /// definitions, and the entities of the page. An INSERT among them places a block of its name that holds only its attribute
        /// definitions; read that block with <see cref="CadRemoteDocument.GetBlock(string, int, int)"/> to see the rest.
        /// </summary>
        public DxfBlockTableRecord Block { get; }

        /// <summary>
        /// Gets a dynamic block whole, a copy in a small drawing of its own with all its entities, its parameters and its actions,
        /// so that the parameters and actions can be read, and the block written into another drawing as a record
        /// (<see cref="CadRemoteDocument.AddRecords"/>) stays dynamic. Only where asked for (<see cref="CadRemoteDocument.GetBlock(string, int, int, bool)"/>
        /// with <c>dynamic</c> true); null for a block that is not dynamic, for a block of more than 100 000 objects or one the
        /// answer cannot hold, and for an app of a version that does not send it. The named blocks the definition inserts arrive as
        /// stubs holding their attribute definitions only, as the INSERTs of a shallow read do: read each with
        /// <see cref="CadRemoteDocument.GetBlock(string, int, int)"/> to see the rest.
        /// </summary>
        public DxfBlockTableRecord Dynamic { get; }

        /// <summary>Gets the number of entities the block holds that are not attribute definitions, which the pages are cut from.</summary>
        public int Total { get; }

        /// <summary>Gets how many of those entities the page skipped.</summary>
        public int Skip { get; }
    }
}
