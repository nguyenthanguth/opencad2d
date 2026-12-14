using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// The blocks a walk down the INSERTs of a drawing is inside right now, innermost last, so that a block that holds an
    /// INSERT of itself, directly or through other blocks (a damaged file can), is gone into once and not for ever: with 4
    /// such INSERTs a walk 12 levels deep is 16.7 million visits. AutoCAD's AUDIT deletes the INSERT that closes the loop;
    /// a walk that stops at it sees the block as the drawing is after AUDIT. Made one level at a time, so that a walk needs
    /// no set to add to and take from; the walk of a drawing with no such block is never stopped by it.
    /// </summary>
    internal sealed class CadBlockPath
    {
        private readonly CadBlockPath _outer;
        private readonly DxfBlockTableRecord _block;

        private CadBlockPath(CadBlockPath outer, DxfBlockTableRecord block)
        {
            _outer = outer;
            _block = block;
        }

        /// <summary>Goes into a block, unless the walk is inside it already.</summary>
        /// <param name="outer">The blocks the walk is inside; null at the top, in a space.</param>
        /// <param name="block">The block to go into.</param>
        /// <param name="inner">The path with <paramref name="block"/> added, to hand to the walk inside it; null where it was refused.</param>
        /// <returns>True where the walk may go into the block; false where it is inside it already, the INSERT that closes the loop.</returns>
        internal static bool TryEnter(CadBlockPath outer, DxfBlockTableRecord block, out CadBlockPath inner)
        {
            for (CadBlockPath path = outer; path != null; path = path._outer)
            {
                if (ReferenceEquals(path._block, block))
                {
                    inner = null;
                    return false;
                }
            }

            inner = new CadBlockPath(outer, block);
            return true;
        }
    }
}
