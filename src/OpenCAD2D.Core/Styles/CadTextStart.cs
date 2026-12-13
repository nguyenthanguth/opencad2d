using System;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// Where a justified text starts, for code that makes or changes texts outside the commands (a Python script over a file,
    /// a plugin). AutoCAD draws a TEXT, an attribute definition or an attribute from its first point, the start of its
    /// baseline, and does not work it out again from the point the text stands about when it opens a file; the app writes the
    /// first point for every text it makes, and this does the same for a text that code made or changed: a text 40 wide and 10
    /// high centred about (100, 50) is saved starting at (80, 45), not at (100, 50).
    /// </summary>
    public static class CadTextStart
    {
        /// <summary>
        /// Gives a text that code added to the drawing its first point, where the code left the first point at the point the
        /// text stands about. A text with a first point of its own, an aligned or fitted text, a text on its baseline and an
        /// entity that is no text are left as they are.
        /// </summary>
        /// <param name="document">The drawing the text is in.</param>
        /// <param name="entity">The entity added.</param>
        /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
        public static void RealignAdded(CadDocument document, DxfEntity entity)
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            if (entity == null)
            {
                throw new ArgumentNullException(nameof(entity));
            }

            CadCommands.RealignAdded(document, entity);
        }

        /// <summary>
        /// Reads what decides where a text starts (its words, height, turn, style, width factor, slant, mirroring and
        /// justification), to be given to <see cref="RealignChanged"/> after the text is changed.
        /// </summary>
        /// <param name="entity">The entity, before the change.</param>
        /// <returns>The key; null for a text on its baseline and for an entity that is no text.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="entity"/> is null.</exception>
        public static string KeyOf(DxfEntity entity)
        {
            if (entity == null)
            {
                throw new ArgumentNullException(nameof(entity));
            }

            return CadCommands.StartKey(entity);
        }

        /// <summary>
        /// Gives a text that code changed its first point again, when what <see cref="KeyOf"/> read before the change has
        /// changed (its words made longer, its height or its justification changed). Call it only for a text whose first point
        /// the code left as it was.
        /// </summary>
        /// <param name="document">The drawing the text is in.</param>
        /// <param name="entity">The entity, after the change.</param>
        /// <param name="keyBefore">What <see cref="KeyOf"/> gave before the change.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="document"/> or <paramref name="entity"/> is null.</exception>
        public static void RealignChanged(CadDocument document, DxfEntity entity, string keyBefore)
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            if (entity == null)
            {
                throw new ArgumentNullException(nameof(entity));
            }

            CadCommands.RealignIfDriven(document, entity, keyBefore);
        }
    }
}
