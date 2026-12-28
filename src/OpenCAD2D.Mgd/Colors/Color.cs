using System;
using System.ComponentModel;
using System.Globalization;
using GeometryHelper.Dxf;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.Colors
{
    /// <summary>
    /// A colour, as AutoCAD's <c>Color</c>: by layer, by block, an index of the 255 (<c>FromColorIndex(ColorMethod.ByAci, 1)</c>
    /// is red), or red, green and blue of its own (<c>FromRgb(10, 20, 30)</c>, whose nearest index is 168). A colour read from
    /// a drawing keeps the names of its colour book and colour; OpenCAD2D has no books, so <see cref="FromNames"/> refuses
    /// every name.
    /// </summary>
    [TypeConverter(typeof(ColorConverter))]
    public sealed class Color : DisposableWrapper, ICloneable, IComparable
    {
        // The words of 1 to 7, which AutoCAD names for an index.
        internal static readonly string[] Names = { "red", "yellow", "green", "cyan", "blue", "magenta", "white" };

        private readonly EntityColor _color;

        // The names of a colour of a book read from a drawing; empty for every other.
        private readonly string _book;
        private readonly string _name;

        /// <summary>Makes a colour by layer.</summary>
        public Color()
            : this(new EntityColor(ColorMethod.ByLayer, 0)) { }

        private Color(EntityColor color, string book = "", string name = "")
        {
            _color = color;
            _book = book;
            _name = name;
        }

        // What every read goes through: AutoCAD 2021 stops with a fatal error at a read of a disposed colour.
        private EntityColor Value => IsDisposed ? throw new ObjectDisposedException(nameof(Color)) : _color;

        /// <summary>Gets the colour as one number.</summary>
        public EntityColor EntityColor => Value;

        /// <summary>Gets how the colour is given.</summary>
        public ColorMethod ColorMethod => Value.ColorMethod;

        /// <summary>Gets the index: 0 by block, 1 to 255, 256 by layer, 257 none; a pen has none (eInvalidKey).</summary>
        public short ColorIndex => Value.IsByPen ? throw new Exception(ErrorStatus.InvalidKey) : Value.ColorIndex;

        /// <summary>Gets red; 0 unless the colour is one of its own.</summary>
        public byte Red => Value.Red;

        /// <summary>Gets green; 0 unless the colour is one of its own.</summary>
        public byte Green => Value.Green;

        /// <summary>Gets blue; 0 unless the colour is one of its own.</summary>
        public byte Blue => Value.Blue;

        /// <summary>Gets the colour drawn: an index's own, black by block, white by layer and for none.</summary>
        public System.Drawing.Color ColorValue
        {
            get
            {
                EntityColor color = Value;
                int rgb =
                    color.IsByColor ? color.TrueColor
                    : color.IsByAci ? EntityColor.LookUpRgb((byte)Math.Abs(color.ColorIndex))
                    : color.IsByBlock ? 0
                    : 0xFFFFFF;
                return System.Drawing.Color.FromArgb(unchecked((int)0xFF000000) | (rgb & 0xFFFFFF));
            }
        }

        /// <summary>Gets the pen; -1 unless the colour is by pen.</summary>
        public short PenIndex => Value.PenIndex;

        /// <summary>Gets the name of the colour in its book, as <c>PANTONE Yellow C</c>; empty for a colour of no book.</summary>
        public string ColorName => Read(_name);

        /// <summary>Gets the name of the colour's book, as <c>PANTONE+ Solid Coated</c>; empty for a colour of no book.</summary>
        public string BookName => Read(_book);

        /// <summary>Gets whether the colour has a name of a book.</summary>
        public bool HasColorName => ColorName.Length > 0;

        /// <summary>Gets whether the colour has a book.</summary>
        public bool HasBookName => BookName.Length > 0;

        /// <summary>Gets the colour in words: red, 8, 10,20,30, BYLAYER, BYBLOCK; the colour's name for one of a book.</summary>
        public string ColorNameForDisplay
        {
            get
            {
                EntityColor color = Value;

                if (_name.Length > 0)
                {
                    return _name;
                }

                switch (color.ColorMethod)
                {
                    case ColorMethod.ByLayer:
                        return "BYLAYER";
                    case ColorMethod.ByBlock:
                        return "BYBLOCK";
                    case ColorMethod.ByColor:
                        return string.Format(CultureInfo.InvariantCulture, "{0},{1},{2}", Red, Green, Blue);
                    case ColorMethod.ByAci:
                        int index = Math.Abs(color.ColorIndex);
                        return index >= 1 && index <= Names.Length
                            ? Names[index - 1]
                            : index.ToString(CultureInfo.InvariantCulture);
                    case ColorMethod.Foreground:
                        return "Foreground";
                    case ColorMethod.None:
                        return string.Empty;
                    default:
                        return "Unknown";
                }
            }
        }

        /// <summary>Gets the key of the colour in the dictionary of books, <c>book$colour</c>; null for a colour of no book.</summary>
        public string DictionaryKey => HasBookName ? BookName + "$" + ColorName : null;

        /// <summary>Gets the length of <see cref="DictionaryKey"/>.</summary>
        public int DictionaryKeyLength => DictionaryKey?.Length ?? 0;

        /// <summary>Gets the name of the palette the colour is of.</summary>
        public string Description => Read("AutoCAD Color Index");

        /// <summary>Gets the same as <see cref="Description"/>.</summary>
        public string Explanation => Description;

        /// <summary>Gets whether the colour is the layer's.</summary>
        public bool IsByLayer => Value.IsByLayer;

        /// <summary>Gets whether the colour is the block reference's.</summary>
        public bool IsByBlock => Value.IsByBlock;

        /// <summary>Gets whether the colour is red, green and blue of its own.</summary>
        public bool IsByColor => Value.IsByColor;

        /// <summary>Gets whether the colour is an index.</summary>
        public bool IsByAci => Value.IsByAci;

        /// <summary>Gets whether the colour is a pen.</summary>
        public bool IsByPen => Value.IsByPen;

        /// <summary>Gets whether the colour is drawn against the background: the foreground, or index 7.</summary>
        public bool IsForeground => Value.IsForeground;

        /// <summary>Gets whether there is no colour.</summary>
        public bool IsNone => Value.IsNone;

        /// <summary>
        /// Makes a colour of an index: 0 by block, 1 to 255 (negative for a layer off), 256 by layer, 257 none; another
        /// number is eOutOfRange. As in AutoCAD 2021 the index decides and the method given does not.
        /// </summary>
        /// <param name="colorMethod">Not used.</param>
        /// <param name="colorIndex">The index.</param>
        /// <returns>The colour.</returns>
        public static Color FromColorIndex(ColorMethod colorMethod, short colorIndex) =>
            new Color(EntityColor.FromIndex(colorIndex));

        /// <summary>Makes a colour of its own.</summary>
        /// <param name="red">Red.</param>
        /// <param name="green">Green.</param>
        /// <param name="blue">Blue.</param>
        /// <returns>The colour.</returns>
        public static Color FromRgb(byte red, byte green, byte blue) => new Color(new EntityColor(red, green, blue));

        /// <summary>Makes a colour of its own from a .NET colour; its alpha is left out.</summary>
        /// <param name="value">The colour.</param>
        /// <returns>The colour.</returns>
        public static Color FromColor(System.Drawing.Color value) => FromRgb(value.R, value.G, value.B);

        /// <summary>Makes a colour of its own from a WPF colour; its alpha is left out.</summary>
        /// <param name="value">The colour.</param>
        /// <returns>The colour.</returns>
        public static Color FromColor(System.Windows.Media.Color value) => FromRgb(value.R, value.G, value.B);

        /// <summary>Makes a colour of a colour in one number.</summary>
        /// <param name="eclr">The number.</param>
        /// <returns>The colour.</returns>
        public static Color FromEntityColor(EntityColor eclr) => new Color(eclr);

        /// <summary>Refuses with eBadColor: OpenCAD2D has no colour books to find a name in.</summary>
        /// <param name="colorName">The name of the colour.</param>
        /// <param name="bookName">The name of the book.</param>
        /// <returns>Nothing.</returns>
        public static Color FromNames(string colorName, string bookName) => throw new Exception(ErrorStatus.BadColor);

        /// <summary>
        /// Reads a key <c>book$colour</c>: another text is a <see cref="FormatException"/>, and a key of that shape is
        /// eBadColor, as OpenCAD2D has no colour books.
        /// </summary>
        /// <param name="name">The key.</param>
        /// <returns>Nothing.</returns>
        public static Color FromDictionaryName(string name)
        {
            if (name == null)
            {
                throw new NullReferenceException();
            }

            string[] parts = name.Split('$');
            return parts.Length == 2
                ? FromNames(parts[1], parts[0])
                : throw new FormatException("A color of a book is written book$color.");
        }

        /// <summary>Gives another colour that is the same.</summary>
        /// <returns>The copy.</returns>
        public object Clone() => new Color(Value, _book, _name);

        /// <summary>
        /// Compares two colours by their one number, then the names of their books and colours; anything that is no colour
        /// comes before (-1).
        /// </summary>
        /// <param name="obj">The other colour.</param>
        /// <returns>-1, 0 or 1.</returns>
        public int CompareTo(object obj)
        {
            if (!(obj is Color other))
            {
                return -1;
            }

            int way = Value.TrueColor.CompareTo(other.Value.TrueColor);
            way = way != 0 ? way : string.CompareOrdinal(_book, other._book);
            way = way != 0 ? way : string.CompareOrdinal(_name, other._name);
            return Math.Sign(way);
        }

        /// <summary>
        /// Answers as AutoCAD 2021's <c>&gt;</c>, which gives a number: 1 when the first colour's number is the smaller, -1
        /// when it is the larger, 0 when they are equal.
        /// </summary>
        /// <param name="a">One colour.</param>
        /// <param name="b">The other.</param>
        /// <returns>-1, 0 or 1.</returns>
        public static int operator >(Color a, Color b) => -Compare(a, b);

        /// <summary>Answers as AutoCAD 2021's <c>&lt;</c>: <see cref="CompareTo"/> of the two.</summary>
        /// <param name="a">One colour.</param>
        /// <param name="b">The other.</param>
        /// <returns>-1, 0 or 1.</returns>
        public static int operator <(Color a, Color b) => Compare(a, b);

        /// <summary>Gets whether two colours are both null, or the same colour.</summary>
        /// <param name="a">One colour.</param>
        /// <param name="b">The other.</param>
        /// <returns>True when they are the same.</returns>
        public static bool operator ==(Color a, Color b) =>
            a is null || b is null
                ? a is null && b is null
                : a._color == b._color && a._book == b._book && a._name == b._name;

        /// <summary>Gets whether two colours differ.</summary>
        /// <param name="a">One colour.</param>
        /// <param name="b">The other.</param>
        /// <returns>True when they differ.</returns>
        public static bool operator !=(Color a, Color b) => !(a == b);

        /// <inheritdoc/>
        public override bool Equals(object obj) => obj is Color other && this == other;

        /// <inheritdoc/>
        public override int GetHashCode() => Value.TrueColor;

        /// <inheritdoc/>
        public override string ToString() => ColorNameForDisplay;

        /// <summary>Gives <see cref="ColorNameForDisplay"/>.</summary>
        /// <param name="provider">Not used.</param>
        /// <returns>The words.</returns>
        public string ToString(IFormatProvider provider) => ColorNameForDisplay;

        // The colour of an entity or a layer of the library.
        internal static Color Of(DxfColor color)
        {
            switch (color.ColorMethod)
            {
                case DxfColorMethod.ByLayer:
                case DxfColorMethod.ByBlock:
                case DxfColorMethod.ByAci:
                    return new Color(EntityColor.FromIndex(color.ColorIndex));
                case DxfColorMethod.Foreground:
                    return new Color(new EntityColor(ColorMethod.Foreground));
                case DxfColorMethod.ByColor:
                    string full = color.ColorName ?? string.Empty;
                    int cut = full.IndexOf('$');
                    return new Color(
                        new EntityColor(color.Red, color.Green, color.Blue),
                        cut < 0 ? string.Empty : full.Substring(0, cut),
                        full.Substring(cut + 1)
                    );
                default:
                    return new Color(new EntityColor(ColorMethod.None));
            }
        }

        // The colour as the library writes it on an entity or a layer. AutoCAD 2021 refuses an entity the colour none and a
        // negative index (eInvalidIndex). The foreground, a layer off and a pen it keeps, which a DXF of the library has no
        // place for (eInvalidInput).
        internal DxfColor ToDxf()
        {
            EntityColor color = Value;

            switch (color.ColorMethod)
            {
                case ColorMethod.ByLayer:
                    return DxfColor.ByLayer;
                case ColorMethod.ByBlock:
                    return DxfColor.ByBlock;
                case ColorMethod.ByAci when color.ColorIndex > 0 && color.ColorIndex < 256:
                    return DxfColor.FromColorIndex(DxfColorMethod.ByAci, color.ColorIndex);
                case ColorMethod.ByAci:
                case ColorMethod.None:
                    throw new Exception(ErrorStatus.InvalidIndex);
                case ColorMethod.ByColor:
                    string full =
                        _name.Length == 0 ? null
                        : _book.Length == 0 ? _name
                        : _book + "$" + _name;
                    return CadBookColors.Of(color.TrueColor & 0xFFFFFF, full);
                default:
                    throw new Exception(ErrorStatus.InvalidInput, "A drawing of OpenCAD2D holds no such colour.");
            }
        }

        // A text that says nothing of the colour is still refused after Dispose.
        private string Read(string text) => IsDisposed ? throw new ObjectDisposedException(nameof(Color)) : text;

        private static int Compare(Color a, Color b) =>
            a is null || b is null ? throw new NullReferenceException() : a.CompareTo(b);
    }
}
