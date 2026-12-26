using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// The annotation of a LEADER erased (an MTEXT, a TOLERANCE or an INSERT): the leader points to none from then on (73 = 3,
    /// no 340), in the same undo step, as AutoCAD 2021's ERASE leaves it. The leaders are found among the reactors of what was
    /// erased, where AutoCAD and the library list them.
    /// </summary>
    internal static class CadLeaderNotes
    {
        /// <summary>Lets go of the annotations an edit erased; a leader erased with its annotation is left as it was.</summary>
        internal static List<CadEditRecord> Follow(
            CadDocument document,
            IReadOnlyList<CadEditRecord> planned,
            IReadOnlyList<CadEditRecord> made
        )
        {
            var followed = new List<CadEditRecord>();

            foreach (IReadOnlyList<CadEditRecord> records in new[] { planned, made })
            {
                foreach (CadEditRecord record in records)
                {
                    if (record.Kind != CadEditRecordKind.Erased || record.Handle == null)
                    {
                        continue;
                    }

                    DxfEntity note = document.FindKept(record.Handle);

                    if (note == null || !note.IsErased || !Annotates(note))
                    {
                        continue;
                    }

                    foreach (string reactor in note.GetPersistentReactorIds())
                    {
                        // By the handle its record gives: asking for the annotation walks the drawing, and it reads none now.
                        if (
                            document.FindEntity(reactor) is DxfLeader leader
                            && !leader.IsErased
                            && string.Equals(leader.AnnotationHandle, note.Handle, StringComparison.OrdinalIgnoreCase)
                        )
                        {
                            leader.PointToNone();
                            followed.Add(
                                new CadEditRecord(CadEditRecordKind.Reshaped, leader.Handle)
                                {
                                    Space = document.FindSpace(leader.Handle)?.Name,
                                }
                            );
                        }
                    }
                }
            }

            return followed;
        }

        /// <summary>
        /// Ties the leaders among the copies of a set to the copies of their annotations, as AutoCAD 2021's COPY, MIRROR and
        /// ARRAY do, whichever of the two was picked first: a leader copied with its annotation points at the copy of it, which
        /// lists it, and one copied without points at none.
        /// </summary>
        /// <param name="set">Each object copied with its copy, in the order they were copied.</param>
        internal static void TieCopies(IReadOnlyList<KeyValuePair<DxfEntity, DxfEntity>> set)
        {
            Dictionary<string, DxfEntity> copies = null;

            foreach (KeyValuePair<DxfEntity, DxfEntity> one in set)
            {
                if (!(one.Key is DxfLeader original) || !(one.Value is DxfLeader copy))
                {
                    continue;
                }

                string named = original.AnnotationHandle;
                copy.PointToNone();

                if (named == null)
                {
                    continue;
                }

                if (copies == null)
                {
                    copies = new Dictionary<string, DxfEntity>(StringComparer.OrdinalIgnoreCase);

                    foreach (KeyValuePair<DxfEntity, DxfEntity> pair in set)
                    {
                        if (pair.Key.Handle != null)
                        {
                            copies[pair.Key.Handle] = pair.Value;
                        }
                    }
                }

                if (copies.TryGetValue(named, out DxfEntity note) && Annotates(note))
                {
                    copy.Annotation = note;
                }
            }
        }

        /// <summary>Ties the leaders among the copies a command made of the objects of the drawing, given by handle.</summary>
        internal static void TieCopies(CadEditScope s, IReadOnlyDictionary<string, DxfEntity> copies)
        {
            var set = new List<KeyValuePair<DxfEntity, DxfEntity>>(copies.Count);

            foreach (string handle in copies.Keys.OrderBy(h => h, StringComparer.Ordinal))
            {
                if (s.Document.FindEntity(handle) is DxfEntity original)
                {
                    set.Add(new KeyValuePair<DxfEntity, DxfEntity>(original, copies[handle]));
                }
            }

            TieCopies(set);
        }

        /// <summary>
        /// Points to none the leaders among objects taken out of a block or otherwise made with nothing to say which object is
        /// the copy of their annotation: the handle they carry is that of the original.
        /// </summary>
        internal static void PointToNone(IEnumerable<DxfEntity> pieces)
        {
            foreach (DxfEntity piece in pieces)
            {
                (piece as DxfLeader)?.PointToNone();
            }
        }

        internal static bool Annotates(DxfEntity entity) =>
            entity is DxfMText || entity is DxfTolerance || entity is DxfBlockReference;
    }
}
