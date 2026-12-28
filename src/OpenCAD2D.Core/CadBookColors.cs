using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// A colour of a colour book, <c>PANTONE+ Solid Coated$PANTONE Yellow C</c>, which the library reads from a drawing and
    /// whose public members make no colour of and write on no entity. OpenCAD2D.Mgd copies such a colour with these.
    /// </summary>
    internal static class CadBookColors
    {
        // The true colour of 0xRRGGBB with the name of its book and colour, null for none.
        internal static DxfColor Of(int rgb, string name) => DxfColor.OfRgb(rgb, name);

        // The name (group 430) an entity's true colour has. Its Color setter takes the name out, so this comes after it.
        internal static void Name(DxfEntity entity, string name)
        {
            if (name != null)
            {
                entity.Item.File.SetCommon(entity.Item, 430, name);
            }
        }
    }
}
