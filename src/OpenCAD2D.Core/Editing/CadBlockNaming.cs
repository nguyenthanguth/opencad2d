using System;
using System.Collections.Generic;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// An item of the drawing that draws a block by its name, as an INSERT, a DIMENSION (its picture) or an ACAD_TABLE does by
    /// group 2, with the block that holds it.
    /// </summary>
    internal readonly struct CadBlockNaming
    {
        private CadBlockNaming(DxfBlockTableRecord holder, DxfItem item, string name, bool isLeader)
        {
            Holder = holder;
            Item = item;
            Name = name;
            IsLeader = isLeader;
        }

        /// <summary>Gets the block that holds the item: a space or a block definition.</summary>
        public DxfBlockTableRecord Holder { get; }

        /// <summary>Gets the item.</summary>
        public DxfItem Item { get; }

        /// <summary>Gets the name of the block it draws; null where the item belongs to no file or cannot be read, and may name any block.</summary>
        public string Name { get; }

        /// <summary>Gets whether the item is a table, whose block no INSERT of it could follow.</summary>
        public bool IsTable => string.Equals(Item.Type, "ACAD_TABLE", StringComparison.Ordinal);

        /// <summary>
        /// Gets whether the item is a LEADER or a MULTILEADER, which draws the blocks of its arrowheads and content when it is
        /// drawn, and has no name of its own (<see cref="Name"/> is null).
        /// </summary>
        public bool IsLeader { get; }

        /// <summary>
        /// Whether an entity of a type may draw a block by name: an INSERT, a dimension of any kind, a table, a LEADER or a
        /// MULTILEADER. A LINE, a TEXT or an ATTRIB of a block reference cannot.
        /// </summary>
        /// <param name="type">The DXF type of the entity.</param>
        /// <returns>Whether the entity may name a block.</returns>
        public static bool CanName(string type) =>
            DxfFile.NamesABlock(type)
            || string.Equals(type, "LEADER", StringComparison.Ordinal)
            || string.Equals(type, "MULTILEADER", StringComparison.Ordinal);

        /// <summary>
        /// The items of every block of the drawing, spaces too, that draw a block by name and are not erased, in the order of the
        /// blocks: INSERTs, DIMENSIONs and tables, and the LEADERs and MULTILEADERs where asked. An item whose record cannot be
        /// read has no name, as one of no file has none.
        /// </summary>
        /// <param name="database">The drawing.</param>
        /// <param name="withLeaders">Whether the LEADERs and MULTILEADERs are among the items.</param>
        /// <returns>The items.</returns>
        public static IEnumerable<CadBlockNaming> In(DxfDatabase database, bool withLeaders = false)
        {
            foreach (DxfBlockTableRecord holder in database.BlockTable)
            {
                foreach (DxfItem item in holder.WalkedItems(out _, out _, out _))
                {
                    if (item.IsRemoved)
                    {
                        continue;
                    }

                    string type = item.Type;
                    bool insert = string.Equals(type, "INSERT", StringComparison.Ordinal);
                    bool leader =
                        withLeaders
                        && (
                            string.Equals(type, "LEADER", StringComparison.Ordinal)
                            || string.Equals(type, "MULTILEADER", StringComparison.Ordinal)
                        );

                    if (
                        !(
                            insert
                            || leader
                            || string.Equals(type, "DIMENSION", StringComparison.Ordinal)
                            || string.Equals(type, "ACAD_TABLE", StringComparison.Ordinal)
                        )
                    )
                    {
                        continue;
                    }

                    yield return new CadBlockNaming(holder, item, leader ? null : NameDrawnBy(item, insert), leader);
                }
            }
        }

        /// <summary>The name an item of a file draws, from its record; null where it belongs to no file or its record cannot be read.</summary>
        private static string NameDrawnBy(DxfItem item, bool insert)
        {
            if (item.File == null)
            {
                return null;
            }

            try
            {
                return DxfReader.NameOf(
                    (
                        insert && item.File.TryInsertGroups(item, out DxfFile.InsertGroups groups)
                            ? groups.Name
                            : item.File.ValueOf(item, 2)
                    ) ?? string.Empty
                );
            }
            catch (Exception)
            {
                // A record that cannot be read names no block we can tell; the caller treats it as naming any.
                return null;
            }
        }

        /// <summary>Gets whether the item names a block, a naming of no file counting as naming any.</summary>
        /// <param name="block">The name of the block.</param>
        /// <returns>True where it names the block or none is known.</returns>
        public bool Names(string block) =>
            Name == null || string.Equals(Name, block, StringComparison.OrdinalIgnoreCase);
    }
}
