using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// What a drawing's file calls an object, <c>SCALE</c>, which the library gives no public member for where it has no
    /// type for the object. OpenCAD2D.Mgd tells an object's class by it.
    /// </summary>
    internal static class CadRecordType
    {
        // Null for an object made in code and in no drawing.
        internal static string Of(DxfDBObject found) => found.Item?.Type;
    }
}
