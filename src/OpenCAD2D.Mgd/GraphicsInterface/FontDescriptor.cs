using System;
using System.Globalization;

namespace OpenCAD2D.GraphicsInterface
{
    /// <summary>A TrueType face by its family and style, as AutoCAD's <c>FontDescriptor</c>.</summary>
    public struct FontDescriptor
    {
        private readonly string _typeFace;

        /// <summary>Makes a face.</summary>
        /// <param name="typeFace">The family, as Arial.</param>
        /// <param name="bold">Whether bold.</param>
        /// <param name="italic">Whether italic.</param>
        /// <param name="characters">The character set of Windows.</param>
        /// <param name="pitchAndFamily">The pitch and family of Windows.</param>
        public FontDescriptor(string typeFace, bool bold, bool italic, int characters, int pitchAndFamily)
        {
            _typeFace = typeFace;
            Bold = bold;
            Italic = italic;
            CharacterSet = characters;
            PitchAndFamily = pitchAndFamily;
        }

        /// <summary>Gets the family; empty where none is named.</summary>
        public string TypeFace => _typeFace ?? string.Empty;

        /// <summary>Gets whether bold.</summary>
        public bool Bold { get; }

        /// <summary>Gets whether italic.</summary>
        public bool Italic { get; }

        /// <summary>Gets the character set of Windows.</summary>
        public int CharacterSet { get; }

        /// <summary>Gets the pitch and family of Windows.</summary>
        public int PitchAndFamily { get; }

        /// <summary>Gets whether two name the same face, letters' case counted.</summary>
        /// <param name="a">One.</param>
        /// <param name="b">The other.</param>
        /// <returns>True where all five are the same.</returns>
        public static bool operator ==(FontDescriptor a, FontDescriptor b) => a.Equals(b);

        /// <summary>Gets whether two name different faces.</summary>
        /// <param name="a">One.</param>
        /// <param name="b">The other.</param>
        /// <returns>True where any of the five differs.</returns>
        public static bool operator !=(FontDescriptor a, FontDescriptor b) => !a.Equals(b);

        /// <inheritdoc/>
        public override bool Equals(object obj) =>
            obj is FontDescriptor other
            && string.Equals(TypeFace, other.TypeFace, StringComparison.Ordinal)
            && Bold == other.Bold
            && Italic == other.Italic
            && CharacterSet == other.CharacterSet
            && PitchAndFamily == other.PitchAndFamily;

        /// <inheritdoc/>
        public override int GetHashCode() => HashCode.Combine(TypeFace, Bold, Italic, CharacterSet, PitchAndFamily);

        /// <summary>Writes the face as AutoCAD does: bold, character set, italic, pitch and family, family.</summary>
        /// <returns>As (True,1,False,34,Arial).</returns>
        public override string ToString() => ToString(null);

        /// <summary>Writes the face with a format provider's numbers.</summary>
        /// <param name="provider">The provider; null for the current culture.</param>
        /// <returns>The text.</returns>
        public string ToString(IFormatProvider provider) =>
            string.Format(
                provider ?? CultureInfo.CurrentCulture,
                "({0},{1},{2},{3},{4})",
                Bold,
                CharacterSet,
                Italic,
                PitchAndFamily,
                TypeFace
            );
    }
}
