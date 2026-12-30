using System.Linq;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// What the record of an object says and the library gives no member for: what OpenCAD2D.Mgd needs for a dictionary
    /// with a default.
    /// </summary>
    internal static class CadObjectRecords
    {
        // The default entry of an ACDBDICTIONARYWDFLT.
        private const int DefaultGroup = 340;

        /// <summary>
        /// Erases a dictionary a tool made, with the dictionaries and records it holds, as AutoCAD erases one; the library's
        /// own Erase takes none. False for one the drawing lives by: the root and its ACAD entries.
        /// </summary>
        internal static bool EraseDictionary(DxfDatabase drawing, DxfDBDictionary dictionary)
        {
            DxfDBDictionary root = drawing.NamedObjectsDictionary;

            if (
                ReferenceEquals(dictionary, root)
                || root.Handle == dictionary.Handle
                || root.Any(e =>
                    e.Value?.Handle == dictionary.Handle
                    && e.Key.StartsWith("ACAD", System.StringComparison.OrdinalIgnoreCase)
                )
            )
            {
                return false;
            }

            EraseHeld(dictionary);

            if (
                drawing.TryGetObject(dictionary.OwnerHandle, out DxfDBObject owner)
                && owner.ExtensionDictionary?.Handle == dictionary.Handle
            )
            {
                owner.ReleaseExtensionDictionary();
            }
            else
            {
                DxfDBDictionary.EraseFromOwner(dictionary, dictionary.Item.File);
            }

            return true;
        }

        private static void EraseHeld(DxfDBDictionary dictionary)
        {
            foreach (DxfDBDictionaryEntry entry in dictionary.ToList())
            {
                if (entry.Value is DxfDBDictionary held)
                {
                    EraseHeld(held);
                }

                if (entry.Value != null)
                {
                    DxfDBDictionary.EraseFromOwner(entry.Value, dictionary.Item.File);
                }
            }
        }

        /// <summary>
        /// The groups of the record of an object as one text, by which OpenCAD2D.Mgd tells whether it was changed in place;
        /// empty for an object in no file.
        /// </summary>
        internal static string TextOf(DxfDBObject found)
        {
            if (found?.Item == null)
            {
                return string.Empty;
            }

            var text = new System.Text.StringBuilder();

            foreach (DxfTypedValue group in found.Item.File.GroupsOf(found.Item))
            {
                text.Append(group.TypeCode).Append(':').Append(group.Value).Append('\n');
            }

            return text.ToString();
        }

        /// <summary>The type the record is written under, as <c>ACDBDICTIONARYWDFLT</c>; null for an object in no file.</summary>
        internal static string TypeOf(DxfDBObject found) => found.Item?.Type;

        /// <summary>The handle of the default entry of a dictionary; null for none.</summary>
        internal static string DefaultOf(DxfDBDictionary dictionary)
        {
            foreach (DxfTypedValue group in dictionary.Item.File.GroupsOf(dictionary.Item))
            {
                if (group.TypeCode == DefaultGroup)
                {
                    return group.Value.Trim();
                }
            }

            return null;
        }
    }
}
