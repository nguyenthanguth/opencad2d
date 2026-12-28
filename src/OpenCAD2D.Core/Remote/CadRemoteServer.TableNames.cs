using GeometryHelper.Dxf;
using OpenCAD2D.Remote;

namespace OpenCAD2D
{
    /// <summary>The names of the linetypes, text styles and dimension styles of a drawing, which a client gives the objects it reads on demand.</summary>
    /// <remarks>
    /// An object read from the app can be given a style or linetype the drawing has but the object does not use, and the library
    /// refuses a name its own file has no record of. A small drawing that named every record of a drawing of 1 000 styles would
    /// weigh 120 KB more per record kind and cost the library 0.2 s to build, so an answer that carries objects names none of
    /// them, and a client asks for the names (<see cref="RemoteOps.TableNames"/>) when one is set on an object it read. A record of
    /// an external reference (<c>grid|DASHED</c>) cannot be set by name and is left out; one of the drawing's own with a |
    /// (<c>x|zl</c>), which AutoCAD 2021's entmod gives, is named like any other.
    /// </remarks>
    public sealed partial class CadRemoteServer
    {
        private static JsonObject TableNames(CadDocument document)
        {
            DxfDatabase database = document.Database;
            var linetypes = new JsonArray();
            var textStyles = new JsonArray();
            var dimStyles = new JsonArray();

            foreach (DxfLinetypeTableRecord record in database.LinetypeTable)
            {
                if (IsSettable(record))
                {
                    linetypes.Add(record.Name);
                }
            }

            foreach (DxfTextStyleTableRecord record in database.TextStyleTable)
            {
                if (IsSettable(record))
                {
                    textStyles.Add(record.Name);
                }
            }

            foreach (DxfDimStyleTableRecord record in database.DimStyleTable)
            {
                if (IsSettable(record))
                {
                    dimStyles.Add(record.Name);
                }
            }

            return new JsonObject()
                .Set("linetypes", linetypes)
                .Set("textStyles", textStyles)
                .Set("dimStyles", dimStyles);
        }

        private static bool IsSettable(DxfSymbolTableRecord record) =>
            !string.IsNullOrEmpty(record.Name) && !record.IsDependent;
    }
}
