using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Text;
using SkiaSharp;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// Splits the letters of a text drawn in a TrueType face into runs, each in a face that has its glyph, as AutoCAD 2021 draws
    /// a letter its font lacks through the font linking of Windows. The canvas draws a letter a face has no glyph for as the
    /// face's empty box: the Vietnamese letters of U+1EA0 to U+1EF9 (ạ ỗ ợ ...) in Gulim or Malgun Gothic, which an MTEXT made
    /// on a Korean machine names for them (<c>\fGulim|b0|i0|c129|p50;ỗ</c>).
    /// </summary>
    /// <remarks>
    /// A letter the face has stays in the face. One it lacks is looked for in Arial, Segoe UI, Tahoma and Times New Roman, in
    /// that order, in the face's weight and slant, then in the font Windows gives for it; where none has it, it stays in the
    /// face, which draws its box. The letters of ASCII and the spaces are never moved.
    /// </remarks>
    internal static class CadGlyphFallback
    {
        private static readonly string[] Families = { "Arial", "Segoe UI", "Tahoma", "Times New Roman" }; // not translated: the PDF's own syntax or names, a fault of the writer, or what Remote reads

        private readonly struct ChosenKey : IEquatable<ChosenKey>
        {
            public readonly int Weight;
            public readonly int Slant;
            public readonly int CodePoint;

            public ChosenKey(int weight, int slant, int codePoint)
            {
                Weight = weight;
                Slant = slant;
                CodePoint = codePoint;
            }

            public bool Equals(ChosenKey other) =>
                Weight == other.Weight && Slant == other.Slant && CodePoint == other.CodePoint;

            public override bool Equals(object obj) => obj is ChosenKey other && Equals(other);

            public override int GetHashCode()
            {
                unchecked
                {
                    int hash = Weight;
                    hash = (hash * 397) ^ Slant;
                    hash = (hash * 397) ^ CodePoint;
                    return hash;
                }
            }
        }

        private readonly struct MatchKey : IEquatable<MatchKey>
        {
            public readonly int Weight;
            public readonly int Slant;
            public readonly string Family;

            public MatchKey(int weight, int slant, string family)
            {
                Weight = weight;
                Slant = slant;
                Family = family ?? string.Empty;
            }

            public bool Equals(MatchKey other) =>
                Weight == other.Weight
                && Slant == other.Slant
                && string.Equals(Family, other.Family, StringComparison.Ordinal);

            public override bool Equals(object obj) => obj is MatchKey other && Equals(other);

            public override int GetHashCode()
            {
                unchecked
                {
                    int hash = Weight;
                    hash = (hash * 397) ^ Slant;
                    hash = (hash * 397) ^ StringComparer.Ordinal.GetHashCode(Family);
                    return hash;
                }
            }
        }

        // The face found for a letter by its weight, slant and number; null for a letter no face has. Kept for good, as the
        // typefaces the canvas matches are not disposed.
        private static readonly ConcurrentDictionary<ChosenKey, SKTypeface> Chosen =
            new ConcurrentDictionary<ChosenKey, SKTypeface>();

        // The face of each family in a weight and slant, null for a family the machine has not, so that letters drawn in one
        // family are one run.
        private static readonly ConcurrentDictionary<MatchKey, SKTypeface> Matched =
            new ConcurrentDictionary<MatchKey, SKTypeface>();

        /// <summary>
        /// A line as the face draws it (<see cref="CadTextInk.DrawnDot"/>): U+00B7 as the face's U+2219 where it has only
        /// that, so that the dot is not taken from another face, and U+2205 as its U+00D8 where it has no U+2205.
        /// </summary>
        internal static string DrawnDot(SKFont own, string text, Func<int, string> linked = null) =>
            text == null || text.IndexOfAny(CadTextInk.Redrawn) < 0
                ? text
                : CadTextInk.DrawnDot(text, c => own.ContainsGlyph(c) || (c == 0x2205 && linked?.Invoke(c) != null));

        /// <summary>
        /// Returns the index of the first non-ASCII, non-whitespace character in <paramref name="text"/> that
        /// <paramref name="own"/> lacks a glyph for, or -1 when <paramref name="own"/> already holds every glyph.
        /// </summary>
        internal static int FirstMissingGlyph(SKFont own, string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return -1;
            }

            for (int i = 0; i < text.Length; i++)
            {
                char ch = text[i];

                if (ch < 0x80)
                {
                    continue;
                }

                int c = ch;
                int length = 1;

                if (char.IsHighSurrogate(ch) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
                {
                    c = char.ConvertToUtf32(ch, text[i + 1]);
                    length = 2;
                }

                if (!char.IsWhiteSpace(text, i) && !own.ContainsGlyph(c))
                {
                    return i;
                }

                i += length - 1;
            }

            return -1;
        }

        /// <summary>
        /// Checks whether <paramref name="own"/> already holds every glyph of <paramref name="text"/> (all ASCII, spaces, or
        /// present in <paramref name="own"/>) without allocating. When false, fills <paramref name="runs"/> with the split runs.
        /// </summary>
        internal static bool TrySingleFace(
            SKFont own,
            SKTypeface face,
            string text,
            List<KeyValuePair<string, SKTypeface>> runs,
            StringBuilder buffer,
            Func<int, string> linked = null
        )
        {
            int firstMissing = FirstMissingGlyph(own, text);

            if (firstMissing < 0)
            {
                return true;
            }

            runs.Clear();
            buffer.Clear();
            SKTypeface runFace = face;

            if (firstMissing > 0)
            {
                buffer.Append(text, 0, firstMissing);
            }

            for (int i = firstMissing; i < text.Length; i++)
            {
                int c = text[i];
                int length = 1;

                if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
                {
                    c = char.ConvertToUtf32(text[i], text[i + 1]);
                    length = 2;
                }

                SKTypeface drawn =
                    c < 0x80 || char.IsWhiteSpace(text, i) || own.ContainsGlyph(c)
                        ? face
                        : Linked(face, c, linked) ?? Other(face, c) ?? face;

                if (buffer.Length > 0 && !ReferenceEquals(drawn, runFace))
                {
                    runs.Add(new KeyValuePair<string, SKTypeface>(buffer.ToString(), runFace));
                    buffer.Clear();
                }

                runFace = drawn;
                buffer.Append(text, i, length);
                i += length - 1;
            }

            if (runs.Count == 0 && ReferenceEquals(runFace, face))
            {
                buffer.Clear();
                return true;
            }

            runs.Add(new KeyValuePair<string, SKTypeface>(buffer.ToString(), runFace));
            buffer.Clear();
            return false;
        }

        /// <summary>
        /// The runs of a line, each the letters one face draws, in their order: the face's own, or the face the letters it lacks
        /// are drawn in. A line of letters the face has, or of ASCII, is one run in the face itself.
        /// </summary>
        /// <param name="face">The face of the text.</param>
        /// <param name="text">The line.</param>
        /// <param name="linked">The family of the linked font a letter of a TEXT is taken from, null for a letter that is not.</param>
        /// <returns>The runs, each its letters and the face they are drawn in; one run for an empty line.</returns>
        internal static List<KeyValuePair<string, SKTypeface>> Runs(
            SKTypeface face,
            string text,
            Func<int, string> linked = null
        )
        {
            var runs = new List<KeyValuePair<string, SKTypeface>>();
            text = text ?? string.Empty;
            int from = 0;

            while (from < text.Length && text[from] < 0x80)
            {
                from++;
            }

            if (from == text.Length)
            {
                runs.Add(new KeyValuePair<string, SKTypeface>(text, face));
                return runs;
            }

            using (var own = new SKFont(face))
            {
                text = DrawnDot(own, text, linked);

                if (TrySingleFace(own, face, text, runs, new StringBuilder(), linked))
                {
                    runs.Add(new KeyValuePair<string, SKTypeface>(text, face));
                }
            }

            return runs;
        }

        // The face of each linked family that draws a letter, null for one that does not.
        private static readonly ConcurrentDictionary<(MatchKey, int), SKTypeface> LinkedChosen =
            new ConcurrentDictionary<(MatchKey, int), SKTypeface>();

        // The face of the linked font a letter of a TEXT is measured in, where the machine draws it.
        private static SKTypeface Linked(SKTypeface face, int c, Func<int, string> linked)
        {
            string family = linked?.Invoke(c);

            if (family == null)
            {
                return null;
            }

            SKFontStyle style = face.FontStyle;
            var key = (new MatchKey(style.Weight, (int)style.Slant, family), c);

            // Asked for at every frame, of every such letter: looked at once.
            if (!LinkedChosen.TryGetValue(key, out SKTypeface found))
            {
                found = Matching(family, style);
                found = LinkedChosen.GetOrAdd(key, found != null && Has(found, c) ? found : null);
            }

            return found;
        }

        /// <summary>The face that draws a letter a face lacks, in its weight and slant; null where none has it.</summary>
        internal static SKTypeface Other(SKTypeface face, int c)
        {
            // A bold italic the system makes is the regular file opened again, slanted as it is drawn: the letter it lacks
            // is looked for in the look that was asked for.
            SKFontStyle style = SkiaCanvasRenderer.SlantOf(face) != 0f ? SKFontStyle.BoldItalic : face.FontStyle;
            var key = new ChosenKey(style.Weight, (int)style.Slant, c);

            if (Chosen.TryGetValue(key, out SKTypeface found))
            {
                return found;
            }

            foreach (string family in Families)
            {
                SKTypeface candidate = Matching(family, style);

                if (candidate != null && Has(candidate, c))
                {
                    found = candidate;
                    break;
                }
            }

            if (found == null)
            {
                SKTypeface linked = SKFontManager.Default.MatchCharacter(face.FamilyName, style, null, c);

                if (linked != null && Has(linked, c))
                {
                    SKTypeface styled = Matching(linked.FamilyName, style);
                    found = styled != null && Has(styled, c) ? styled : linked;
                }
            }

            return Chosen.GetOrAdd(key, found);
        }

        private static SKTypeface Matching(string family, SKFontStyle style)
        {
            var key = new MatchKey(style.Weight, (int)style.Slant, family);

            if (Matched.TryGetValue(key, out SKTypeface face))
            {
                return face;
            }

            face = SKFontManager.Default.MatchFamily(family, style);
            return Matched.GetOrAdd(key, face);
        }

        private static bool Has(SKTypeface face, int c)
        {
            using (var font = new SKFont(face))
            {
                return font.ContainsGlyph(c);
            }
        }
    }
}
