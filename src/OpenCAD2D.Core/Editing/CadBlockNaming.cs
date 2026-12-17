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
        private CadBlockNaming(DxfBlockTableRecord holder, DxfItem item, string name)
        {
            Holder = holder;
            Item = item;
            Name = name;
        }

        /// <summary>Gets the block that holds the item: a space or a block definition.</summary>
        public DxfBlockTableRecord Holder { get; }

        /// <summary>Gets the item.</summary>
        public DxfItem Item { get; }

        /// <summary>Gets the name of the block it draws; null where the item belongs to no file and may name any block.</summary>
        public string Name { get; }

        /// <summary>Gets whether the item is a table, whose block no INSERT of it could follow.</summary>
        public bool IsTable => string.Equals(Item.Type, "ACAD_TABLE", StringComparison.Ordinal);

        /// <summary>
        /// The items of every block of the drawing, spaces too, that draw a block by name and are not erased, in the order of the
        /// blocks: INSERTs, DIMENSIONs and tables.
        /// </summary>
        /// <param name="database">The drawing.</param>
        /// <returns>The items.</returns>
        public static IEnumerable<CadBlockNaming> In(DxfDatabase database)
        {
            foreach (DxfBlockTableRecord holder in database.BlockTable)
            {
                foreach (DxfItem item in holder.WalkedItems(out _, out _, out _))
                {
                    if (
                        item.IsRemoved
                        || !(
                            string.Equals(item.Type, "INSERT", StringComparison.Ordinal)
                            || string.Equals(item.Type, "DIMENSION", StringComparison.Ordinal)
                            || string.Equals(item.Type, "ACAD_TABLE", StringComparison.Ordinal)
                        )
                    )
                    {
                        continue;
                    }

                    yield return new CadBlockNaming(
                        holder,
                        item,
                        item.File == null ? null : DxfReader.NameOf(item.File.ValueOf(item, 2) ?? string.Empty)
                    );
                }
            }
        }

        /// <summary>Gets whether the item names a block, a naming of no file counting as naming any.</summary>
        /// <param name="block">The name of the block.</param>
        /// <returns>True where it names the block or none is known.</returns>
        public bool Names(string block) =>
            Name == null || string.Equals(Name, block, StringComparison.OrdinalIgnoreCase);
    }
}
