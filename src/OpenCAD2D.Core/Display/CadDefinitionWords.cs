using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// What an attribute definition of a space shows, as AutoCAD 2021 does: its tag, whether it is constant, invisible, of an
    /// empty default or holds a field (AutoCAD plots the tag FT, not the field's number). Only one whose field has no mark for
    /// it, as entmake makes it, shows its value (12346 of 12345+1). Inside an INSERT it is not this: a constant definition shows its value
    /// and the others nothing. <see cref="DxfDBText.TextString"/> stays the default value, for all that reads the value.
    /// </summary>
    internal static class CadDefinitionWords
    {
        /// <summary>
        /// The words a text of a space shows: the tag of an attribute definition, else <see cref="DxfDBText.TextString"/>, which
        /// is what a definition shows too where its field has no mark (<see cref="CadFields.HasUnmarkedField"/>).
        /// </summary>
        internal static string Of(DxfDBText text) =>
            text is DxfAttributeDefinition definition && !CadFields.HasUnmarkedField(definition)
                ? definition.Tag
                : text.TextString;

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
        /// What EXPLODE makes of an entity. The attribute definitions of an INSERT of a space are placed by their tags before
        /// they are moved, as AutoCAD 2021 does: held by the right at -20 and inserted at a scale of -1, 1, the definition
        /// stands held at 20 and reads from there on. Only they are measured in the fonts: the other objects come out as
        /// <see cref="DxfEntity.Explode"/> gives them.
        /// </summary>
        internal static IReadOnlyList<DxfEntity> Explode(CadDocument document, DxfEntity entity)
        {
            IReadOnlyList<DxfEntity> pieces = entity.Explode();

            // A mirrored INSERT keeps its words readable, as AutoCAD 2021's does, where they can be measured: without the
            // fonts a TEXT on the left of its baseline comes out written backwards.
            if (
                entity is DxfBlockReference mirrored
                && mirrored.BlockTransform.GetDeterminant() < 0.0
                && pieces.Any(p => p is DxfDBText)
            )
            {
                using (new Lisp.LispActiveX.MeasuringScope(document))
                {
                    pieces = entity.Explode();
                }
            }

            return entity is DxfBlockReference insert && insert.Owner is DxfBlockTableRecord { IsLayout: true }
                ? PlacedByTags(document, insert, pieces)
                : pieces;
        }

        /// <summary>
        /// The pieces an INSERT explodes into, its attribute definitions placed by their tags before they are moved, where the
        /// library placed them by their default values.
        /// </summary>
        internal static IReadOnlyList<DxfEntity> PlacedByTags(
            CadDocument document,
            DxfBlockReference insert,
            IReadOnlyList<DxfEntity> pieces
        )
        {
            if (!pieces.Any(p => p is DxfAttributeDefinition))
            {
                return pieces;
            }

            using (new Lisp.LispActiveX.MeasuringScope(document))
            {
                IReadOnlyList<DxfEntity> placed = insert.ExplodeKeeping((e, t) => e is DxfAttributeDefinition, true);

                // Those of a block inside the block, which a sheared INSERT takes apart too, are left as they come.
                if (placed.Count != pieces.Count(p => p is DxfAttributeDefinition))
                {
                    return pieces;
                }

                var definitions = new Queue<DxfEntity>(placed);
                return pieces.Select(p => p is DxfAttributeDefinition ? definitions.Dequeue() : p).ToList();
            }
        }

        /// <summary>
        /// A copy of an entity moved, to go into a space or a block: an attribute definition that goes from one to the other is
        /// placed by the words of where it goes before it is moved, so that a mirror turns it over by them.
        /// </summary>
        internal static DxfEntity Moved(CadDocument document, DxfEntity entity, GeoTransform3 into, bool space)
        {
            if (!(entity is DxfAttributeDefinition))
            {
                return Copied(entity, into);
            }

            using (new Lisp.LispActiveX.MeasuringScope(document))
            {
                return entity.TransformedCopy(into, true, space);
            }
        }

        /// <summary>
        /// A copy of an entity of a REFEDIT moved back into its block, the inverse of <see cref="Moved"/>: an attribute
        /// definition is measured in the same fonts, so that a mirror turns it back as it was turned over.
        /// </summary>
        internal static DxfEntity MovedBack(CadDocument document, DxfEntity entity, GeoTransform3 inverse)
        {
            if (!(entity is DxfAttributeDefinition))
            {
                return Copied(entity, inverse);
            }

            using (new Lisp.LispActiveX.MeasuringScope(document))
            {
                return entity.GetTransformedCopy(inverse);
            }
        }

        // A table is scaled where it stands, as a clone: AutoCAD 2021 scales its margins and heights with it, which the
        // library does only so; a transformed copy keeps the margins.
        private static DxfEntity Copied(DxfEntity entity, GeoTransform3 by)
        {
            if (!(entity is DxfTable table))
            {
                return entity.GetTransformedCopy(by);
            }

            var copy = (DxfTable)table.Clone();
            copy.TransformBy(by);
            return copy;
        }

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
