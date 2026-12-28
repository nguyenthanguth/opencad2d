using System;
using GeometryHelper.Dxf;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.Colors
{
    /// <summary>
    /// A colour as one number, as AutoCAD's <c>EntityColor</c>: how it is given in the high byte, and the red, green and
    /// blue, the index, the layer or the pen below. Index 1 is 0xC3000001, the colour 10,20,30 is 0xC20A141E.
    /// </summary>
    public readonly struct EntityColor
    {
        private const int Low = 0xFFFFFF;

        private readonly int _value;

        /// <summary>Makes a colour of a kind that needs no number: by block, foreground, none or layer off.</summary>
        /// <param name="value">The kind.</param>
        public EntityColor(ColorMethod value)
        {
            if (
                value != ColorMethod.ByBlock
                && value != ColorMethod.Foreground
                && value != ColorMethod.None
                && value != ColorMethod.LayerOff
            )
            {
                throw new ArgumentOutOfRangeException(nameof(value));
            }

            _value = Of(value, 0);
        }

        /// <summary>
        /// Makes a colour of an index (-255 to 257: 0 by block, 256 by layer, 257 none), of a layer's index or of a pen.
        /// </summary>
        /// <param name="value">How the colour is given: by the index, by layer or by pen.</param>
        /// <param name="index">The number.</param>
        public EntityColor(ColorMethod value, int index)
        {
            switch (value)
            {
                case ColorMethod.ByLayer:
                    if (index > Low)
                    {
                        throw new Exception(ErrorStatus.OutOfRange);
                    }

                    _value = Of(value, index);
                    break;
                case ColorMethod.ByPen:
                    if (index < 0 || index > Low)
                    {
                        throw new ArgumentOutOfRangeException(nameof(index));
                    }

                    _value = Of(value, index);
                    break;
                case ColorMethod.ByAci:
                    if (index < short.MinValue || index > short.MaxValue)
                    {
                        throw new ArgumentOutOfRangeException(nameof(index));
                    }

                    _value = OfIndex(index);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(value));
            }
        }

        /// <summary>Makes a colour of its own red, green and blue.</summary>
        /// <param name="red">Red.</param>
        /// <param name="green">Green.</param>
        /// <param name="blue">Blue.</param>
        public EntityColor(byte red, byte green, byte blue) =>
            _value = Of(ColorMethod.ByColor, (red << 16) | (green << 8) | blue);

        /// <summary>Makes a colour of its own from 0xRRGGBB; the high byte given is left out.</summary>
        /// <param name="trueColor">Red, green and blue.</param>
        public EntityColor(int trueColor) => _value = Of(ColorMethod.ByColor, trueColor);

        /// <summary>Gets how the colour is given.</summary>
        public ColorMethod ColorMethod => (ColorMethod)((uint)_value >> 24);

        /// <summary>
        /// Gets the index: 0 by block, 256 by layer, 257 none, 7 for a pen and the foreground; of a colour of its own the
        /// nearest index.
        /// </summary>
        public short ColorIndex
        {
            get
            {
                switch (ColorMethod)
                {
                    case ColorMethod.ByBlock:
                        return 0;
                    case ColorMethod.ByLayer:
                        return 256;
                    case ColorMethod.None:
                        return 257;
                    case ColorMethod.ByAci:
                        return unchecked((short)_value);
                    case ColorMethod.ByColor:
                        return LookUpAci(Red, Green, Blue);
                    case ColorMethod.LayerOff:
                        return (short)-LookUpAci(0, 0, 0);
                    default:
                        return 7;
                }
            }
        }

        /// <summary>Gets red; 0 unless the colour is one of its own.</summary>
        public byte Red => IsByColor ? (byte)(_value >> 16) : (byte)0;

        /// <summary>Gets green; 0 unless the colour is one of its own.</summary>
        public byte Green => IsByColor ? (byte)(_value >> 8) : (byte)0;

        /// <summary>Gets blue; 0 unless the colour is one of its own.</summary>
        public byte Blue => IsByColor ? (byte)_value : (byte)0;

        /// <summary>Gets the whole number.</summary>
        public int TrueColor => _value;

        /// <summary>Gets the pen; -1 unless the colour is by pen.</summary>
        public short PenIndex => IsByPen ? unchecked((short)_value) : (short)-1;

        /// <summary>Gets the layer's index of a colour by layer; -1 for another colour.</summary>
        public int LayerIndex =>
            IsByLayer || ColorMethod == ColorMethod.LayerOff || ColorMethod == ColorMethod.LayerFrozen
                ? (_value << 8) >> 8
                : -1;

        /// <summary>Gets whether the colour is the layer's.</summary>
        public bool IsByLayer => ColorMethod == ColorMethod.ByLayer;

        /// <summary>Gets whether the colour is the block reference's.</summary>
        public bool IsByBlock => ColorMethod == ColorMethod.ByBlock;

        /// <summary>Gets whether the colour is red, green and blue of its own.</summary>
        public bool IsByColor => ColorMethod == ColorMethod.ByColor;

        /// <summary>Gets whether the colour is an index of the 255.</summary>
        public bool IsByAci => ColorMethod == ColorMethod.ByAci;

        /// <summary>Gets whether the colour is a pen.</summary>
        public bool IsByPen => ColorMethod == ColorMethod.ByPen;

        /// <summary>Gets whether the colour is drawn against the background: the foreground, or index 7.</summary>
        public bool IsForeground => ColorMethod == ColorMethod.Foreground || (IsByAci && unchecked((short)_value) == 7);

        /// <summary>Gets whether there is no colour.</summary>
        public bool IsNone => ColorMethod == ColorMethod.None;

        /// <summary>Gets whether the colour marks a layer turned off, as a negative index does.</summary>
        public bool IsLayerOff => ColorMethod == ColorMethod.LayerOff || (IsByAci && unchecked((short)_value) < 0);

        /// <summary>Gets whether the colour marks a frozen layer.</summary>
        public bool IsLayerFrozen => ColorMethod == ColorMethod.LayerFrozen;

        /// <summary>Gets whether the colour marks a layer that is frozen or off.</summary>
        public bool IsLayerFrozenOrOff => IsLayerFrozen || IsLayerOff;

        /// <summary>Gives the red, green and blue of an index as 0xRRGGBB; 0 for index 0.</summary>
        /// <param name="colorIndex">The index.</param>
        /// <returns>0xRRGGBB.</returns>
        public static int LookUpRgb(byte colorIndex) =>
            colorIndex == 0 ? 0 : DxfColor.FromColorIndex(DxfColorMethod.ByAci, colorIndex).ColorValue;

        /// <summary>Gives the index of 1 to 255 whose colour is nearest, the first of equals: 10,20,30 gives 168.</summary>
        /// <param name="red">Red.</param>
        /// <param name="green">Green.</param>
        /// <param name="blue">Blue.</param>
        /// <returns>The index.</returns>
        public static byte LookUpAci(byte red, byte green, byte blue) =>
            (byte)DxfColor.FromRgb(red, green, blue).ColorIndex;

        /// <summary>Gets whether two colours are given the same way with the same number.</summary>
        /// <param name="a">One colour.</param>
        /// <param name="b">The other.</param>
        /// <returns>True when they are the same.</returns>
        public static bool operator ==(EntityColor a, EntityColor b) => a._value == b._value;

        /// <summary>Gets whether two colours differ.</summary>
        /// <param name="a">One colour.</param>
        /// <param name="b">The other.</param>
        /// <returns>True when they differ.</returns>
        public static bool operator !=(EntityColor a, EntityColor b) => a._value != b._value;

        /// <inheritdoc/>
        public override bool Equals(object obj) => obj is EntityColor other && other._value == _value;

        /// <inheritdoc/>
        public override int GetHashCode() => _value;

        // The index of a colour or a drawing: 0, 256 and 257 are the colours by block, by layer and none.
        internal static EntityColor FromIndex(int index) => new EntityColor(ColorMethod.ByAci, index);

        private static int Of(ColorMethod method, int number) => ((int)method << 24) | (number & Low);

        private static int OfIndex(int index)
        {
            if (index < -255 || index > 257)
            {
                throw new Exception(ErrorStatus.OutOfRange);
            }

            switch (index)
            {
                case 0:
                    return Of(ColorMethod.ByBlock, 0);
                case 256:
                    return Of(ColorMethod.ByLayer, 0);
                case 257:
                    return Of(ColorMethod.None, 0);
                default:
                    return Of(ColorMethod.ByAci, index & 0xFFFF);
            }
        }
    }
}
