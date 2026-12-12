using System;
using System.Collections.Generic;

namespace OpenCAD2D
{
    /// <summary>What a step of the drawing did to one entity, as AutoCAD 2021's database events tell it.</summary>
    internal enum CadObjectChange
    {
        /// <summary>The entity is new: <c>ObjectAppended</c>, <c>vlr-objectAppended</c>.</summary>
        Appended,

        /// <summary>The entity is there before and after and was changed: <c>ObjectModified</c>, <c>vlr-objectModified</c>.</summary>
        Modified,

        /// <summary>The entity is gone: <c>ObjectErased</c> with Erased true, <c>vlr-objectErased</c>.</summary>
        Erased,

        /// <summary>The entity is back: <c>ObjectErased</c> with Erased false, <c>vlr-objectUnErased</c>.</summary>
        Unerased,
    }

    /// <summary>
    /// The one place that tells what a step did to each entity: the events of C# (<see cref="CadDocument.ObjectAppended"/>,
    /// <see cref="CadDocument.ObjectModified"/>, <see cref="CadDocument.ObjectErased"/>) and the reactors of AutoLISP
    /// (<c>vlr-acdb-reactor</c>, <c>vlr-object-reactor</c>) both read it, so that they never disagree.
    /// </summary>
    internal static class CadObjectChanges
    {
        /// <summary>
        /// What happened to each entity the records of a change touch, by handle in numeric order (shorter first, then letter case
        /// ignored), each once. The entity is asked whether it was in the drawing before the change and after it, from its records:
        /// one the records add was not there before and one they erase is not there after, so that an entity both added and erased
        /// by the change is reported not at all; it is <c>appended</c> where only there after an edit, <c>unerased</c> where only
        /// there after an undo, a redo or a rollback, <c>erased</c> where only there before and <c>modified</c> where there both
        /// times. An undo or a rollback runs the records backwards: what they added is gone after it, what they erased is back.
        /// </summary>
        /// <param name="kind">What made the change; only an edit, an undo, a redo and a rollback tell of entities.</param>
        /// <param name="records">The records of the change, in any order; may be null.</param>
        /// <returns>The entities and what happened to them; empty where the change has no records or is of another kind.</returns>
        internal static List<KeyValuePair<string, CadObjectChange>> Of(
            CadChangeKind kind,
            IReadOnlyList<CadEditRecord> records
        )
        {
            var result = new List<KeyValuePair<string, CadObjectChange>>();

            if (
                records == null
                || (
                    kind != CadChangeKind.Edit
                    && kind != CadChangeKind.Undo
                    && kind != CadChangeKind.Redo
                    && kind != CadChangeKind.Rollback
                )
            )
            {
                return result;
            }

            bool backwards = kind == CadChangeKind.Undo || kind == CadChangeKind.Rollback;
            var index = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var names = new List<string>();
            var flags = new List<byte>();

            for (int i = 0; i < records.Count; i++)
            {
                CadEditRecord record = records[i];

                if (record.Handle == null)
                {
                    continue;
                }

                if (!index.TryGetValue(record.Handle, out int at))
                {
                    at = names.Count;
                    index.Add(record.Handle, at);
                    names.Add(record.Handle);
                    flags.Add(0);
                }

                // A record of an object put in the place of one of its own handle says nothing of whether it is there: the handle is
                // listed, so that one with such records alone is modified, and the other records of the handle decide the rest.
                if (record.ReplacesObject)
                {
                    continue;
                }

                if (record.Kind == CadEditRecordKind.Added)
                {
                    flags[at] |= 1;
                }
                else if (record.Kind == CadEditRecordKind.Erased)
                {
                    flags[at] |= 2;
                }
            }

            for (int at = 0; at < names.Count; at++)
            {
                bool added = (flags[at] & 1) != 0;
                bool erased = (flags[at] & 2) != 0;
                bool before = backwards ? !erased : !added;
                bool after = backwards ? !added : !erased;

                if (!before && !after)
                {
                    continue;
                }

                CadObjectChange what =
                    !before ? (kind == CadChangeKind.Edit ? CadObjectChange.Appended : CadObjectChange.Unerased)
                    : after ? CadObjectChange.Modified
                    : CadObjectChange.Erased;
                result.Add(new KeyValuePair<string, CadObjectChange>(names[at], what));
            }

            result.Sort(CompareHandles);
            return result;
        }

        /// <summary>Orders two handles numerically: the shorter first, then letter case ignored, then as written.</summary>
        private static int CompareHandles(
            KeyValuePair<string, CadObjectChange> a,
            KeyValuePair<string, CadObjectChange> b
        )
        {
            int order = a.Key.Length.CompareTo(b.Key.Length);

            if (order == 0)
            {
                order = string.Compare(a.Key, b.Key, StringComparison.OrdinalIgnoreCase);
            }

            return order != 0 ? order : string.CompareOrdinal(a.Key, b.Key);
        }
    }
}
