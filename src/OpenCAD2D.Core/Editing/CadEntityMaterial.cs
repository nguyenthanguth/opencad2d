using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// The material an entity names, its group 347, which the library keeps and gives no member for: what OpenCAD2D.Mgd
    /// reads and writes for a tool's <c>Entity.MaterialId</c>.
    /// </summary>
    internal static class CadEntityMaterial
    {
        private const int Group = 347;

        /// <summary>The handle of the material; null for an entity that names none, which is by layer.</summary>
        internal static string Of(DxfEntity entity) => entity.Item.File.CommonValueOf(entity.Item, Group);

        /// <summary>Names a material by its handle; null to name none.</summary>
        internal static void Set(DxfEntity entity, string handle) =>
            entity.Item.File.SetCommon(entity.Item, Group, handle);
    }
}
