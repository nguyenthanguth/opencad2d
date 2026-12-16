using System;
using System.Collections.Generic;
using System.Globalization;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// Which draw order the runs of a display list follow: the state of the block's draw order table (the SORTENTSTABLE
    /// <see cref="DxfDrawOrderTable"/> reads) when the list was drawn, so that a patch finds the table as it was and keeps the
    /// order the list has, without reading the table again. A table that is written again (DRAWORDER, TEXTTOFRONT, a hatch sent
    /// to the back) is a record of other bytes, so a list drawn from the table before it does not match it; so is a drawing read
    /// again by an undo. The table is held by the bytes of its record, weakly, so that a list kept never pins a closed drawing.
    /// </summary>
    /// <remarks>
    /// The entities are drawn in the order of their sort handles, the lowest first, and one the table does not list sorts by its
    /// own handle. An entity added to a space stands last, as the older entities do, only where its sort handle is not below
    /// theirs: <see cref="StandsLast"/> says so, reading the table once for each stamp.
    /// </remarks>
    internal sealed class DrawOrderStamp
    {
        private readonly WeakReference<byte[]> _bytes;
        private readonly int _start;
        private readonly int _end;

        // The sort handles the table gives, by entity, and the highest sort handle of any entity, read at the first call of
        // StandsLast and raised by each entity it lets stand last.
        private HashSet<ulong> _listed;
        private ulong _top;

        private DrawOrderStamp(DxfFile.Rec record)
        {
            _bytes = new WeakReference<byte[]>(record.Bytes);
            _start = record.Start;
            _end = record.End;
        }

        /// <summary>The stamp of a table as it stands now; null where its record cannot be read, so that the list is not kept in its order.</summary>
        internal static DrawOrderStamp Of(DxfDrawOrderTable table)
        {
            if (!TryRecord(table, out DxfFile.Rec record))
            {
                return null;
            }

            return new DrawOrderStamp(record);
        }

        /// <summary>Whether a table is the table this stamp was made of, its record not written since.</summary>
        internal bool Is(DxfDrawOrderTable table) =>
            TryRecord(table, out DxfFile.Rec record)
            && record.Start == _start
            && record.End == _end
            && _bytes.TryGetTarget(out byte[] bytes)
            && ReferenceEquals(bytes, record.Bytes);

        /// <summary>
        /// Whether an entity added to the space is drawn after every other entity of the list given, which holds the entities the
        /// table orders: the table gives it no sort handle, and its own handle is not below any sort handle there is. Where it
        /// is, it is taken for one more, the next to be added to be asked against it. False where that cannot be told, as of a
        /// handle that is not a number or a table that cannot be read.
        /// </summary>
        /// <param name="older">The list the entity is added to, drawn in the order of the table.</param>
        /// <param name="table">The table this stamp is of (<see cref="Is"/>).</param>
        /// <param name="handle">The handle of the entity added.</param>
        internal bool StandsLast(DisplayList2 older, DxfDrawOrderTable table, string handle)
        {
            if (!TryHex(handle, out ulong own) || !ReadKeys(older, table) || _listed.Contains(own) || own < _top)
            {
                return false;
            }

            _top = own;
            return true;
        }

        private static bool TryRecord(DxfDrawOrderTable table, out DxfFile.Rec record)
        {
            record = default;

            if (table?.Item == null || table.IsErased)
            {
                return false;
            }

            try
            {
                record = table.Item.File.RecordAt(table.Item, 0);
                return record.Bytes != null;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private bool ReadKeys(DisplayList2 older, DxfDrawOrderTable table)
        {
            if (_listed != null)
            {
                return true;
            }

            var listed = new HashSet<ulong>();
            ulong top = 0UL;

            try
            {
                bool entity = false;
                ulong own = 0UL;

                // The groups of the table in pairs: the entity (331) and its sort handle (5).
                foreach (DxfTypedValue group in table.Item.File.ObjectGroupsOf(table.Item))
                {
                    if (group.TypeCode == 331)
                    {
                        entity = TryHex(group.Value, out own);
                    }
                    else if (group.TypeCode == 5 && entity)
                    {
                        if (TryHex(group.Value, out ulong sort))
                        {
                            listed.Add(own);
                            top = Math.Max(top, sort);
                        }

                        entity = false;
                    }
                }

                for (int run = 0; run < older.RunCount; run++)
                {
                    if (!TryHex(older.RunHandle(run), out ulong key))
                    {
                        return false;
                    }

                    top = Math.Max(top, key);
                }
            }
            catch (Exception)
            {
                return false;
            }

            _listed = listed;
            _top = top;
            return true;
        }

        private static bool TryHex(string text, out ulong value)
        {
            value = 0UL;
            return text != null
                && ulong.TryParse(text.Trim(), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out value);
        }
    }
}
