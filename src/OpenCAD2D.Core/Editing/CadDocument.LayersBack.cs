using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// U and REDO of steps that changed layers alone (a colour, off, frozen, locked, LAYOFF, LAYFRZ, LAYON, LAYERP): the layers'
    /// records are written back into the open drawing, which is not read again. It is done only where the drawing as it stands
    /// and the drawing of the step differ inside <c>LAYER</c> records and nowhere else, and the drawing saved after it is the
    /// step's byte for byte; else the drawing is read from the step's bytes, as for every other step: so it is for the first
    /// edit after a U of something made, which raised <c>$HANDSEED</c> that the step before it has not. In a DWG of 38 712
    /// entities and 6 421 blocks the U of a layer's colour takes 0.1 s where reading the drawing takes 0.4 s.
    /// </summary>
    public sealed partial class CadDocument
    {
        // The most bytes between the first and the last difference that are looked through: a LAYER table of 4 MB holds some
        // 20 000 layers.
        private const int MostToCompare = 4 << 20;

        /// <summary>Gets how many times an undo or a redo wrote layer records back into the open drawing, for a test.</summary>
        internal int LayersPutBack { get; private set; }

        /// <summary>Gets how many times an undo or a redo saved the open drawing to set it against a step, for a test.</summary>
        internal int LayersCompared { get; private set; }

        /// <summary>Gets or sets whether layer records are written back at all, for a test to compare with the drawing read.</summary>
        internal bool PutsLayersBack { get; set; } = true;

        // Whether every record is of a layer's own values: no setting, no layer added or renamed, no named view or layer state.
        private static bool AreLayerValues(IReadOnlyList<CadEditRecord> records) =>
            records.Count > 0
            && records.All(r =>
                r.Kind == CadEditRecordKind.TableChanged
                && r.IsLayerLook
                && !r.IsViewOrState
                && !r.AddsLayer
                && r.Property != "Rename layer"
            );

        // Whether writing layers back can give a state: the steps changed layer values alone, and the state has the open
        // drawing's $HANDSEED, which only goes up in an open drawing. A state of before a U of something made has a lower one:
        // it is read, with no save and compare first to learn it, which cost more than the reading (0.52 s for 0.16).
        private bool MayBePutBack(KeptState state, IReadOnlyList<CadEditRecord> records) =>
            AreLayerValues(records) && string.Equals(state.Handseed, Database.Handseed, StringComparison.Ordinal);

        // Makes the open drawing the one of the state by writing its LAYER records, where that does it; false where it does
        // not, the drawing then to be read from the state.
        private bool TryPutLayersBack(KeptState state, IReadOnlyList<CadEditRecord> records)
        {
            if (!PutsLayersBack || RefEdit != null || !MayBePutBack(state, records))
            {
                return false;
            }

            byte[] wanted = state.Bytes.Unpack();
            LayersCompared++;
            SavedSlices now = SaveSlices();
            int shorter = Math.Min(wanted.Length, (int)now.Length);
            int head = CommonHead(now, wanted);

            if (head == wanted.Length && now.Length == wanted.Length)
            {
                LayersPutBack++;
                return true;
            }

            int differs = LastDifference(now, wanted);
            int tail = Math.Min(differs < 0 ? shorter : (int)now.Length - 1 - differs, shorter - head);
            int from = LayerStartBefore(wanted, head);
            int end = from < 0 ? -1 : RecordStartAfter(wanted, from, wanted.Length - tail);
            int endNow = end < 0 ? -1 : (int)now.Length - (wanted.Length - end);

            if (end < 0 || end - from > MostToCompare || endNow - from > MostToCompare || endNow <= from)
            {
                return false;
            }

            List<byte[]> then = LayerRecords(wanted, from, end - from);
            byte[] middle = Copy(now, from, endNow - from);
            List<byte[]> here = LayerRecords(middle, 0, middle.Length);

            if (then == null || here == null || then.Count != here.Count)
            {
                return false;
            }

            var writes = new List<(DxfLayerTableRecord Layer, byte[] Bytes)>();

            for (int i = 0; i < then.Count; i++)
            {
                if (then[i].Length == here[i].Length && Same(then[i], 0, here[i], 0, then[i].Length) == then[i].Length)
                {
                    continue;
                }

                string handle = ValueOf(then[i], "5");

                if (
                    handle == null
                    || handle != ValueOf(here[i], "5")
                    || ValueOf(then[i], "2") != ValueOf(here[i], "2")
                    || !Database.TryGetObject(handle, out DxfDBObject found)
                    || !(found is DxfLayerTableRecord layer)
                )
                {
                    return false;
                }

                writes.Add((layer, then[i]));
            }

            DxfFile file = Database.File;

            foreach ((DxfLayerTableRecord layer, byte[] bytes) in writes)
            {
                var written = new DxfFile.Builder(file);
                written.Raw(new DxfFile.Rec(bytes, 0, bytes.Length, "LAYER"), 0, bytes.Length);
                file.PutRecord(layer.Item, 0, written);
            }

            // The proof: the drawing saves to the bytes of the state, every one of them.
            SavedSlices after = SaveSlices();

            if (after.Length != wanted.Length || LastDifference(after, wanted) >= 0)
            {
                return false;
            }

            LayersPutBack++;
            return true;
        }

        // The open drawing as the undo list would keep it, the long runs where they lie.
        private SavedSlices SaveSlices()
        {
            var saved = new SavedSlices();
            Database.SaveState(saved);
            saved.Complete();
            return saved;
        }

        // How many bytes of two runs are the same from their starts, eight looked at together: a drawing of 260 MB in 30 ms.
        private static int Same(byte[] a, int aStart, byte[] b, int bStart, int length)
        {
            int at = 0;

            while (at + 8 <= length && BitConverter.ToInt64(a, aStart + at) == BitConverter.ToInt64(b, bStart + at))
            {
                at += 8;
            }

            while (at < length && a[aStart + at] == b[bStart + at])
            {
                at++;
            }

            return at;
        }

        // How many bytes from the start are the same.
        private static int CommonHead(SavedSlices saved, byte[] wanted)
        {
            int at = 0;

            for (int i = 0; i < saved.SliceCount && at < wanted.Length; i++)
            {
                saved.Get(i, out byte[] array, out int start, out int count);
                int length = Math.Min(count, wanted.Length - at);
                int same = Same(array, start, wanted, at, length);
                at += same;

                if (same < length)
                {
                    break;
                }
            }

            return at;
        }

        // The last place of what was saved that differs from the wanted bytes, the two set to end together; -1 for none. Looked
        // for in pieces of 1 MB on several threads: a drawing of 260 MB is compared in a few milliseconds.
        private static int LastDifference(SavedSlices saved, byte[] wanted)
        {
            var pieces = new List<(byte[] Array, int Start, int At, int Count)>();
            int at = 0;

            for (int i = 0; i < saved.SliceCount; i++)
            {
                saved.Get(i, out byte[] array, out int start, out int count);

                for (int done = 0; done < count; done += 1 << 20)
                {
                    pieces.Add((array, start + done, at + done, Math.Min(1 << 20, count - done)));
                }

                at += count;
            }

            int shift = wanted.Length - (int)saved.Length;
            var last = new int[pieces.Count];

            Parallel.For(0, pieces.Count, i =>
            {
                (byte[] array, int start, int begins, int count) = pieces[i];
                int first = Math.Max(0, -shift - begins);
                int length = count - first;
                int from = begins + first + shift;
                last[i] = -1;

                if (length <= 0 || Same(array, start + first, wanted, from, length) == length)
                {
                    return;
                }

                int k = length - 1;

                while (array[start + first + k] == wanted[from + k])
                {
                    k--;
                }

                last[i] = begins + first + k;
            });

            return last.Length == 0 ? -1 : last.Max();
        }

        // The bytes from one place to before another of what was saved.
        private static byte[] Copy(SavedSlices saved, int from, int length)
        {
            var copy = new byte[length];
            int at = 0;

            for (int i = 0; i < saved.SliceCount && at < from + length; i++)
            {
                saved.Get(i, out byte[] array, out int start, out int count);
                int first = Math.Max(from, at);
                int last = Math.Min(from + length, at + count);

                if (last > first)
                {
                    Array.Copy(array, start + first - at, copy, first - from, last - first);
                }

                at += count;
            }

            return copy;
        }

        // The end of the line that begins at a place, past its line feed, and the line without the spaces around it.
        private static int Line(byte[] bytes, int at, int end, out int from, out int length)
        {
            int next = at;

            while (next < end && bytes[next] != (byte)'\n')
            {
                next++;
            }

            int to = next;
            from = at;

            while (to > from && (bytes[to - 1] == (byte)'\r' || bytes[to - 1] == (byte)' '))
            {
                to--;
            }

            while (from < to && bytes[from] == (byte)' ')
            {
                from++;
            }

            length = to - from;
            return Math.Min(end, next + 1);
        }

        private static bool Says(byte[] bytes, int from, int length, string word)
        {
            if (length != word.Length)
            {
                return false;
            }

            for (int i = 0; i < length; i++)
            {
                if (bytes[from + i] != word[i])
                {
                    return false;
                }
            }

            return true;
        }

        // Where the last LAYER record at or before a place begins, at its line of the code 0; -1 for none near. A line of 0
        // followed by a line of LAYER is the code and the value: no code is a word.
        private static int LayerStartBefore(byte[] bytes, int place)
        {
            for (int at = Math.Min(place, bytes.Length - 1); at > 0 && place - at <= MostToCompare; at--)
            {
                if (bytes[at - 1] != (byte)'\n')
                {
                    continue;
                }

                int next = Line(bytes, at, bytes.Length, out int from, out int length);

                if (!Says(bytes, from, length, "0"))
                {
                    continue;
                }

                Line(bytes, next, bytes.Length, out from, out length);

                if (Says(bytes, from, length, "LAYER"))
                {
                    return at;
                }
            }

            return -1;
        }

        // Where the first record that begins at or past a place begins, read pair by pair from the start of a record; -1 for
        // none near.
        private static int RecordStartAfter(byte[] bytes, int record, int place)
        {
            for (int at = record; at < bytes.Length && at - place <= MostToCompare; )
            {
                int next = Line(bytes, at, bytes.Length, out int from, out int length);

                if (at >= place && at > record && Says(bytes, from, length, "0"))
                {
                    return at;
                }

                at = Line(bytes, next, bytes.Length, out _, out _);
            }

            return -1;
        }

        // The records of a run of bytes that begins one; null where one of them is not a LAYER.
        private static List<byte[]> LayerRecords(byte[] bytes, int start, int count)
        {
            var records = new List<byte[]>();
            int end = start + count;
            int began = -1;

            for (int at = start; at < end; )
            {
                int value = Line(bytes, at, end, out int from, out int length);
                bool begins = Says(bytes, from, length, "0");
                int next = Line(bytes, value, end, out from, out length);

                if (begins)
                {
                    if (!Says(bytes, from, length, "LAYER"))
                    {
                        return null;
                    }

                    if (began >= 0)
                    {
                        records.Add(Run(bytes, began, at - began));
                    }

                    began = at;
                }
                else if (began < 0)
                {
                    return null;
                }

                at = next;
            }

            if (began < 0)
            {
                return null;
            }

            records.Add(Run(bytes, began, end - began));
            return records;
        }

        private static byte[] Run(byte[] bytes, int from, int length)
        {
            var run = new byte[length];
            Array.Copy(bytes, from, run, 0, length);
            return run;
        }

        // The value of the first group of a code in the bytes of a record, as text; null where it has none.
        private static string ValueOf(byte[] record, string code)
        {
            for (int at = 0; at < record.Length; )
            {
                int value = Line(record, at, record.Length, out int from, out int length);
                bool found = Says(record, from, length, code);
                at = Line(record, value, record.Length, out from, out length);

                if (found)
                {
                    return Encoding.UTF8.GetString(record, from, length);
                }
            }

            return null;
        }
    }
}
