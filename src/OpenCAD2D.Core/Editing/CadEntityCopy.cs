using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// What a copy of an entity in its own drawing is given of its original's extension dictionary, which the library does
    /// for its own copies and gives no member for: what OpenCAD2D.Mgd's DeepCloneObjects needs.
    /// </summary>
    internal static class CadEntityCopy
    {
        /// <summary>Gives a copy the data its original keeps in its extension dictionary, and a block reference its clip, as
        /// AutoCAD's COPY does.</summary>
        internal static void KeepExtension(DxfEntity copy, DxfEntity original)
        {
            if (copy is DxfBlockReference made && original is DxfBlockReference insert)
            {
                made.KeepClipOf(insert);
            }

            copy.KeepExtensionOf(original);
        }

        /// <summary>
        /// Exchanges the extension dictionaries of two objects of one drawing, each with what it holds, for
        /// OpenCAD2D.Mgd's SwapIdWith.
        /// </summary>
        internal static void SwapExtensions(DxfDBObject one, DxfDBObject two)
        {
            DxfFile file = one.Item.File;
            string first = file.ExtensionDictionaryOf(one.Item);
            string second = file.ExtensionDictionaryOf(two.Item);
            DxfItem mine = first == null ? null : file.ObjectItem(first);
            DxfItem theirs = second == null ? null : file.ObjectItem(second);
            file.SetExtensionDictionary(one.Item, second);
            file.SetExtensionDictionary(two.Item, first);

            if (mine != null)
            {
                DxfField.Reown(file, mine, one.Handle, two.Handle);
            }

            if (theirs != null)
            {
                DxfField.Reown(file, theirs, two.Handle, one.Handle);
            }
        }
    }
}
