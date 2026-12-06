using GeometryHelper.Dxf;

namespace OpenCAD2D.Remote
{
    /// <summary>
    /// A block of a drawing of a running OpenCAD2D with one page of its entities, as <see cref="CadRemoteDocument.GetBlock"/> reads
    /// it: the block's definition and all its attribute definitions, and the entities of the page, so that a block of a hundred
    /// thousand entities is read 500 at a time.
    /// </summary>
    public sealed class CadRemoteBlockPage
    {
        internal CadRemoteBlockPage(DxfBlockTableRecord block, int total, int skip, DxfDatabase source = null)
        {
            Block = block;
            Total = total;
            Skip = skip;
            Source = source;
        }

        internal DxfDatabase Source { get; }

        /// <summary>
        /// Gets the block, a copy in a small drawing of its own: its name, base point, units and flags, all its attribute
        /// definitions, and the entities of the page. An INSERT among them places a block of its name that holds only its attribute
        /// definitions; read that block with <see cref="CadRemoteDocument.GetBlock"/> to see the rest.
        /// </summary>
        public DxfBlockTableRecord Block { get; }

        /// <summary>Gets the number of entities the block holds that are not attribute definitions, which the pages are cut from.</summary>
        public int Total { get; }

        /// <summary>Gets how many of those entities the page skipped.</summary>
        public int Skip { get; }
    }
}
