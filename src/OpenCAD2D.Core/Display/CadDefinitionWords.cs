using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// What an attribute definition of a space shows, as AutoCAD 2021 does: its tag, whether it is constant, invisible, of an
    /// empty default or holds a field (AutoCAD plots the tag FT, not the field's number). Inside an INSERT it is not this: a constant definition shows its value
    /// and the others nothing. <see cref="DxfDBText.TextString"/> stays the default value, for all that reads the value.
    /// </summary>
    internal static class CadDefinitionWords
    {
        /// <summary>The words a text of a space shows: the tag of an attribute definition, else <see cref="DxfDBText.TextString"/>.</summary>
        internal static string Of(DxfDBText text) =>
            text is DxfAttributeDefinition definition ? definition.Tag : text.TextString;

        /// <summary>
        /// Lends a drawing the fonts while entities go into it, where an attribute definition is among them: one that goes from
        /// a space into a block or back is placed again by the words of where it goes, which only fonts measure. Null, and
        /// nothing lent, where there is none.
        /// </summary>
        internal static IDisposable Measuring(
            CadDocument document,
            DxfDatabase database,
            IEnumerable<DxfEntity> entities
        ) =>
            entities.Any(e => e is DxfAttributeDefinition)
                ? new Lisp.LispActiveX.MeasuringScope(document, database)
                : null;

        /// <summary>
        /// The longer of a text's words and, for an attribute definition, its tag: for a box that only has to reach far enough,
        /// whether the text is met in a space or in an INSERT.
        /// </summary>
        /// <param name="text">The text.</param>
        /// <param name="words">Its <see cref="DxfDBText.TextString"/>, as already read.</param>
        internal static string Longest(DxfDBText text, string words) =>
            text is DxfAttributeDefinition definition && definition.Tag.Length > (words?.Length ?? 0)
                ? definition.Tag
                : words;

        /// <summary>
        /// The text to measure for what is shown: the text itself, or for an attribute definition that shows its tag a copy of it,
        /// in no file, whose words are the tag, everything else as it stands.
        /// </summary>
        internal static DxfDBText Shown(DxfDBText text)
        {
            if (!(text is DxfAttributeDefinition definition))
            {
                return text;
            }

            string words = Of(definition);

            if (string.Equals(words, definition.TextString, System.StringComparison.Ordinal))
            {
                return text;
            }

            var copy = (DxfAttributeDefinition)definition.Clone();
            copy.IsMTextAttributeDefinition = false;
            copy.TextString = words;
            return copy;
        }

        /// <summary><see cref="Shown(DxfDBText)"/> of a text, and any other entity as it is: what an entity's extents are those of.</summary>
        internal static DxfEntity Shown(DxfEntity entity) => entity is DxfDBText text ? Shown(text) : entity;
    }
}
