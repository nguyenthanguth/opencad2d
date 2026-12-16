using System;
using System.Collections.Generic;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// Which dimensions of a drawing draw with the same picture block, counted in one walk of the drawing for a change that
    /// asks it of many dimensions, and kept right as the change gives a dimension a picture of its own. A change of the arrow
    /// size of 100 dimensions in a drawing of 309 000 objects asked it by a walk for each dimension and took 12.8 s; asked of
    /// one count made on the first question, it takes 1.8 to 2.3 s, one walk of the drawing (0.2 s) and the edit itself. The answer is the one
    /// <see cref="CadPropertyEditor.SharesPicture"/> gives at that moment, and holds only while the change gives pictures to
    /// dimensions through <see cref="CadCommands.OwnPicture"/> alone: one that adds, erases or draws dimensions with other
    /// blocks by itself makes its own walk or a new count.
    /// </summary>
    internal sealed class CadPictureShares
    {
        private readonly DxfDatabase _database;
        private Dictionary<string, int> _uses;
        private Dictionary<DxfDimension, string> _drawnWith;

        /// <summary>Starts a count of a drawing, made when it is first asked.</summary>
        /// <param name="database">The drawing.</param>
        internal CadPictureShares(DxfDatabase database)
        {
            _database = database ?? throw new ArgumentNullException(nameof(database));
        }

        /// <summary>
        /// Whether another dimension of model space, a layout or a block definition draws with the same picture, as
        /// <see cref="CadPropertyEditor.SharesPicture"/> answers it.
        /// </summary>
        /// <param name="dimension">The dimension.</param>
        /// <param name="picture">The picture block it is drawn with.</param>
        /// <returns>True where another active dimension draws with a block of that name.</returns>
        internal bool Shares(DxfDimension dimension, DxfBlockTableRecord picture)
        {
            Count();
            _uses.TryGetValue(picture.Name, out int uses);

            if (
                _drawnWith.TryGetValue(dimension, out string own)
                && string.Equals(own, picture.Name, StringComparison.OrdinalIgnoreCase)
            )
            {
                uses--;
            }

            return uses > 0;
        }

        /// <summary>
        /// Notes that a dimension was given another picture block, so that the questions after it are answered by the blocks
        /// the dimensions draw with now.
        /// </summary>
        /// <param name="dimension">The dimension, with its new block.</param>
        internal void Moved(DxfDimension dimension)
        {
            if (_uses == null || !_drawnWith.TryGetValue(dimension, out string was))
            {
                return;
            }

            _uses[was]--;
            string now = dimension.DimBlock?.Name;

            if (now == null)
            {
                _drawnWith.Remove(dimension);
                return;
            }

            _uses.TryGetValue(now, out int uses);
            _uses[now] = uses + 1;
            _drawnWith[dimension] = now;
        }

        private void Count()
        {
            if (_uses != null)
            {
                return;
            }

            _uses = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            _drawnWith = new Dictionary<DxfDimension, string>();

            foreach (DxfDimension dimension in CadPropertyEditor.ActiveDimensions(_database))
            {
                DxfBlockTableRecord block = dimension.DimBlock;

                if (block == null)
                {
                    continue;
                }

                _uses.TryGetValue(block.Name, out int uses);
                _uses[block.Name] = uses + 1;
                _drawnWith[dimension] = block.Name;
            }
        }
    }
}
