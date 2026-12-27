using System.Collections.Generic;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    public sealed partial class CadTableDrag
    {
        /// <summary>
        /// Sets a drag by a cell's edge grip where the cell stands: on a broken table, the lines of the piece that holds the
        /// row are not where those of the whole table would be.
        /// </summary>
        internal CadTableDrag OnPieceOf(int row)
        {
            var table = TableOf(_document, Handle);
            List<CadTableEditor.TablePiece> pieces = CadTableEditor.Pieces(table);
            int k = pieces.FindLastIndex(p => row >= p.First);

            if (k <= 0)
            {
                return this;
            }

            _elsewhere = Sum(_heights, _heights.Length) - pieces[k].Height;

            if (Kind == CadTableDragKind.RowLine)
            {
                // The rows above the piece's own but its labels are not above it here.
                double above = Sum(_heights, pieces[k].First) - Sum(_heights, pieces[0].First);
                _origin = pieces[k].TopLeft - _down * above;
            }
            else
            {
                _origin = pieces[k].TopLeft;
            }

            return this;
        }
    }
}
