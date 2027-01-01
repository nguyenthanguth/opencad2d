using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// A drawing of R12 is brought to AutoCAD 2018 as it is read, as AutoCAD 2021 brings one on opening it, so that it takes
    /// what a later version brought: a PLINE, a LEADER, a TABLE, a DIMENSION copied out of it. The file stays of R12 until a
    /// save the user names: AutoCAD's QSAVE of such a drawing asks for a name.
    /// </summary>
    internal static class CadR12
    {
        /// <summary>The version a drawing of R12 is brought to.</summary>
        internal const string Version = "AC1032";

        // The drawings brought from R12, and those that could not be, each with what was said of it.
        private static readonly ConditionalWeakTable<DxfDatabase, Note> Notes =
            new ConditionalWeakTable<DxfDatabase, Note>();

        /// <summary>
        /// A drawing just read from a DXF, brought to AutoCAD 2018 where it is of R12; another is given back as it is. One
        /// that cannot be converted, as one holding an entity R12 has not, is given back as it is too, and
        /// <see cref="Sentences"/> says why.
        /// </summary>
        /// <param name="database">The drawing just read.</param>
        /// <param name="stop">What stops the conversion.</param>
        /// <returns>The drawing.</returns>
        /// <exception cref="NotSupportedException">Thrown when a handle of the drawing leaves no room for new ones.</exception>
        internal static DxfDatabase AsCurrent(DxfDatabase database, CancellationToken stop)
        {
            if (database.File.IsDetached || !database.IsR12 || Notes.TryGetValue(database, out _))
            {
                return database;
            }

            try
            {
                DxfDatabase made = database.ConvertR12(Version, out IReadOnlyList<string> said, stop);
                Notes.Add(made, new Note(true, said));
                return made;
            }
            catch (OverflowException exception)
            {
                // Opened of R12, the drawing would be saved to a DWG that cannot be read again: it is not opened.
                throw new NotSupportedException(exception.Message, exception);
            }
            catch (Exception exception)
                when (!(exception is OperationCanceledException || exception is OutOfMemoryException))
            {
                // Whatever stops it, the drawing opens as it did before it was converted at all. A file that gives no
                // version and holds what a later one brought opened so before, and loses nothing: nothing is said of it.
                bool later = database.Version == null && exception is NotSupportedException;
                Notes.Add(
                    database,
                    new Note(
                        false,
                        later
                            ? Array.Empty<string>()
                            : new[]
                            {
                                CadTexts.Lasting(
                                    CadTexts.Format("cmd.r12.the-drawing-stays-of-r12-as", exception.Message)
                                ),
                            }
                    )
                );
                return database;
            }
        }

        /// <summary>Gives a drawing read anew from another what was said of that one.</summary>
        /// <param name="from">The drawing it was read from.</param>
        /// <param name="to">The drawing read anew; it may be the same one.</param>
        internal static void Carry(DxfDatabase from, DxfDatabase to)
        {
            if (!ReferenceEquals(from, to) && Notes.TryGetValue(from, out Note note))
            {
                Notes.Add(to, note);
            }
        }

        /// <summary>Gets whether a drawing was brought from R12 by <see cref="AsCurrent"/>.</summary>
        /// <param name="database">The drawing.</param>
        /// <returns>Whether it was.</returns>
        internal static bool IsConverted(DxfDatabase database) =>
            Notes.TryGetValue(database, out Note note) && note.Converted;

        /// <summary>What <see cref="AsCurrent"/> says of a drawing, a sentence each for the command line; empty for most.</summary>
        /// <param name="database">The drawing.</param>
        /// <returns>The sentences.</returns>
        internal static IReadOnlyList<string> Sentences(DxfDatabase database) =>
            Notes.TryGetValue(database, out Note note) ? note.Said : Array.Empty<string>();

        private sealed class Note
        {
            internal Note(bool converted, IReadOnlyList<string> said)
            {
                Converted = converted;
                Said = said;
            }

            internal bool Converted { get; }

            internal IReadOnlyList<string> Said { get; }
        }
    }
}
