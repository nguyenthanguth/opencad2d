using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// What a copy of an entity in its own drawing is given of its original's extension dictionary, which the library does
    /// for its own copies and gives no member for: what OpenCAD2D.Mgd's DeepCloneObjects needs.
    /// </summary>
    internal static class CadEntityCopy
    {
        /// <summary>Gives a copy the data its original keeps in its extension dictionary, as AutoCAD's COPY does.</summary>
        internal static void KeepExtension(DxfEntity copy, DxfEntity original) => copy.KeepExtensionOf(original);
    }
}
