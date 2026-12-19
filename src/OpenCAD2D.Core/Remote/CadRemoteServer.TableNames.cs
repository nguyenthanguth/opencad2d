using System.Globalization;
using GeometryHelper.Dxf;
using OpenCAD2D.Remote;

namespace OpenCAD2D
{
    /// <summary>
    /// The names of the linetypes, text styles and dimension styles of a drawing, and the stamp that tells a client whether the
    /// names it holds are still the drawing's.
    /// </summary>
    /// <remarks>
    /// An object read from the app can be given a style or linetype the drawing has but the object does not use, and the library
    /// refuses a name its own file has no record of. A small drawing that named every record of a drawing of 1 000 styles would
    /// weigh 120 KB more per record kind and cost the library 0.2 s to build, so an answer that carries objects names only the
    /// stamp of the names (some 40 bytes), and a client that does not hold the names of that stamp asks for them once
    /// (<see cref="RemoteOps.TableNames"/>). A record of an external reference (<c>grid|DASHED</c>) cannot be set by name and is
    /// left out of both.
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
                if (IsSettable(record.Name))
                {
                    linetypes.Add(record.Name);
                }
            }

            foreach (DxfTextStyleTableRecord record in database.TextStyleTable)
            {
                if (IsSettable(record.Name))
                {
                    textStyles.Add(record.Name);
                }
            }

            foreach (DxfDimStyleTableRecord record in database.DimStyleTable)
            {
                if (IsSettable(record.Name))
                {
                    dimStyles.Add(record.Name);
                }
            }

            return new JsonObject()
                .Set("linetypes", linetypes)
                .Set("textStyles", textStyles)
                .Set("dimStyles", dimStyles)
                .Set("stamp", NamesStamp(database));
        }

        /// <summary>
        /// Gives a stamp of the names of the three tables: for each, how many there are and the sum of a hash of each name with its
        /// letters in upper case, so that the order of the table does not matter and a name added, taken away or renamed changes it.
        /// </summary>
        private static string NamesStamp(DxfDatabase database)
        {
            var linetypes = new Stamp();
            var textStyles = new Stamp();
            var dimStyles = new Stamp();

            foreach (DxfLinetypeTableRecord record in database.LinetypeTable)
            {
                linetypes.Add(record.Name);
            }

            foreach (DxfTextStyleTableRecord record in database.TextStyleTable)
            {
                textStyles.Add(record.Name);
            }

            foreach (DxfDimStyleTableRecord record in database.DimStyleTable)
            {
                dimStyles.Add(record.Name);
            }

            return linetypes + "." + textStyles + "." + dimStyles;
        }

        private static bool IsSettable(string name) => !string.IsNullOrEmpty(name) && name.IndexOf('|') < 0;

        private struct Stamp
        {
            private int _count;
            private ulong _sum;

            public void Add(string name)
            {
                if (!IsSettable(name))
                {
                    return;
                }

                ulong hash = 14695981039346656037UL;

                foreach (char c in name)
                {
                    hash = unchecked((hash ^ char.ToUpperInvariant(c)) * 1099511628211UL);
                }

                _count++;
                _sum = unchecked(_sum + hash);
            }

            public override string ToString() =>
                _count.ToString(CultureInfo.InvariantCulture) + ":" + _sum.ToString("x", CultureInfo.InvariantCulture);
        }
    }
}
