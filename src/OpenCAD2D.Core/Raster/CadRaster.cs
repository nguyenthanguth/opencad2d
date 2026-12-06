using System;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// A picture read from a raster file: its size in pixels, the millimetres a pixel is across and up where the file gives a
    /// resolution, whether it is bitonal (one bit a pixel, as a scanned drawing is), and its pixels as 8-bit red, green, blue
    /// and alpha, row by row from the top, the alpha not multiplied into the colour. A picture read for its header alone has no
    /// pixels.
    /// </summary>
    internal sealed class CadRaster
    {
        /// <summary>Gets or sets the pixels across the file holds.</summary>
        internal int Width { get; set; }

        /// <summary>Gets or sets the pixels up the file holds.</summary>
        internal int Height { get; set; }

        /// <summary>Gets or sets the millimetres a pixel is across; nought where the file gives no resolution.</summary>
        internal double MillimetresX { get; set; }

        /// <summary>Gets or sets the millimetres a pixel is up; nought where the file gives no resolution.</summary>
        internal double MillimetresY { get; set; }

        /// <summary>
        /// Gets or sets the unit the file's resolution is given in, as AutoCAD 2021 writes IMAGEDEF group 281:
        /// <see cref="DxfUnit.Inch"/> (5), <see cref="DxfUnit.Centimeter"/> (2), or <see cref="DxfUnit.None"/> (0).
        /// </summary>
        internal DxfUnit ResolutionUnits { get; set; }

        /// <summary>Gets or sets whether the picture is bitonal: one bit a pixel and one plane.</summary>
        internal bool IsBitonal { get; set; }

        /// <summary>
        /// Gets or sets how many pixels of the file went into each pixel kept across and up: 1 for a picture kept whole, more
        /// where it holds more pixels than a screen shows and each kept is the mean of a square of them.
        /// </summary>
        internal int Reduction { get; set; } = 1;

        /// <summary>Gets or sets the pixels kept across: <see cref="Width"/> divided by <see cref="Reduction"/>, rounded up.</summary>
        internal int KeptWidth { get; set; }

        /// <summary>Gets or sets the pixels kept up: <see cref="Height"/> divided by <see cref="Reduction"/>, rounded up.</summary>
        internal int KeptHeight { get; set; }

        /// <summary>Gets or sets the pixels kept, 4 bytes each; null for a picture read for its header alone.</summary>
        internal byte[] Rgba { get; set; }
    }

    /// <summary>
    /// Receives the rows of a picture from the top and keeps them, as they are or, where the picture holds more pixels than
    /// <see cref="MostPixels"/>, each square of pixels as the mean of its colours, so that the thin line of a scanned drawing
    /// is a grey line and not lost.
    /// </summary>
    internal sealed class CadRasterSink
    {
        /// <summary>The most pixels kept: a picture of more is reduced, as the screen shows no more.</summary>
        internal const double MostPixels = 16E6;

        private readonly CadRaster _raster;
        private readonly int _width;
        private readonly int _reduction;
        private readonly int _keptWidth;
        private readonly int _keptHeight;
        private readonly bool _bottomUp;
        private readonly byte[] _rgba;
        private readonly long[] _sums;
        private int _inBlock;
        private int _row;

        /// <summary>Makes a sink for a picture.</summary>
        /// <param name="raster">The picture whose size is set and whose pixels are filled.</param>
        /// <param name="bottomUp">Whether rows will be fed from the bottom up instead of the top down.</param>
        internal CadRasterSink(CadRaster raster, bool bottomUp = false)
        {
            _raster = raster;
            _width = raster.Width;
            _bottomUp = bottomUp;
            _reduction = ReductionFor(raster.Width, raster.Height);
            _keptWidth = (int)Kept(raster.Width, _reduction);
            _keptHeight = (int)Kept(raster.Height, _reduction);
            _rgba = new byte[_keptWidth * _keptHeight * 4];

            if (_reduction > 1)
            {
                _sums = new long[_keptWidth * 4];
            }

            raster.Reduction = _reduction;
            raster.KeptWidth = _keptWidth;
            raster.KeptHeight = _keptHeight;
            raster.Rgba = _rgba;
        }

        /// <summary>
        /// The smallest whole reduction factor whose kept pixel grid fits within <see cref="MostPixels"/>, even for extreme
        /// aspect ratios where one side rounds up to 1 before the other shrinks enough.
        /// </summary>
        internal static int ReductionFor(int width, int height)
        {
            long most = (long)MostPixels;

            if ((long)width * height <= most)
            {
                return 1;
            }

            int lo = Math.Max(2, (int)Math.Ceiling(Math.Sqrt((double)width * height / MostPixels)));

            if (Kept(width, lo) * Kept(height, lo) <= most)
            {
                return lo;
            }

            int hi = Math.Max(width, height);

            while (lo < hi)
            {
                int mid = lo + (hi - lo) / 2;

                if (Kept(width, mid) * Kept(height, mid) <= most)
                {
                    hi = mid;
                }
                else
                {
                    lo = mid + 1;
                }
            }

            return lo;
        }

        private static long Kept(int size, int reduction) => ((long)size + reduction - 1) / reduction;

        /// <summary>
        /// Takes the next row from the top (or from the bottom when constructed bottom-up): <see cref="CadRaster.Width"/>
        /// pixels of 4 bytes, from <paramref name="offset"/>.
        /// </summary>
        /// <param name="rgba">The bytes of the row.</param>
        /// <param name="offset">Where the row starts in them.</param>
        internal void Add(byte[] rgba, int offset)
        {
            if (_row >= _raster.Height)
            {
                return;
            }

            if (_reduction == 1)
            {
                int targetRow = _bottomUp ? _raster.Height - 1 - _row : _row;
                Buffer.BlockCopy(rgba, offset, _rgba, targetRow * _width * 4, _width * 4);
                _row++;
                return;
            }

            for (int x = 0; x < _width; x++)
            {
                int to = x / _reduction * 4;
                int from = offset + x * 4;
                long a = rgba[from + 3];
                _sums[to] += rgba[from] * a;
                _sums[to + 1] += rgba[from + 1] * a;
                _sums[to + 2] += rgba[from + 2] * a;
                _sums[to + 3] += a;
            }

            _inBlock++;
            _row++;

            if (_bottomUp)
            {
                int imageY = _raster.Height - _row;

                if (imageY % _reduction == 0)
                {
                    Flush(imageY / _reduction);
                }
            }
            else if (_inBlock == _reduction || _row == _raster.Height)
            {
                Flush((_row - 1) / _reduction);
            }
        }

        /// <summary>Gives the pixels kept, the rows not given left transparent.</summary>
        internal CadRaster Finish()
        {
            if (_reduction > 1 && _inBlock > 0)
            {
                int outRow = _bottomUp ? (_raster.Height - _row) / _reduction : (_row - 1) / _reduction;
                Flush(outRow);
            }

            return _raster;
        }

        private void Flush(int outRow)
        {
            int rows = _inBlock;

            for (int ox = 0; ox < _keptWidth; ox++)
            {
                int columns = Math.Min(_reduction, _width - ox * _reduction);
                long count = (long)columns * rows;
                int at = (outRow * _keptWidth + ox) * 4;
                long alphaSum = _sums[ox * 4 + 3];
                _rgba[at + 3] = (byte)((alphaSum + count / 2) / count);

                for (int c = 0; c < 3; c++)
                {
                    _rgba[at + c] = alphaSum > 0 ? (byte)((_sums[ox * 4 + c] + alphaSum / 2) / alphaSum) : (byte)0;
                    _sums[ox * 4 + c] = 0;
                }

                _sums[ox * 4 + 3] = 0;
            }

            _inBlock = 0;
        }
    }
}
