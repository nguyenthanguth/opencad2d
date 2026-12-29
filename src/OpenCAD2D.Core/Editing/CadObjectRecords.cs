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
