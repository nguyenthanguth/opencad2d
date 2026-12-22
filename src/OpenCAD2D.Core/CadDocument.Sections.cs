using System.Threading;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>What a DXF is given on being read, as AutoCAD 2021 gives it on opening one.</summary>
    public sealed partial class CadDocument
    {
        /// <summary>
        /// A drawing just read from a DXF as AutoCAD 2021 reads it: one of R12 written without the HEADER or BLOCKS section,
        /// the tables LTYPE, LAYER, STYLE, APPID or DIMSTYLE, or the dimension style Standard is given them, and the header
        /// values left out are AutoCAD's own (<see cref="CadHeaderDefaults"/>). Open, RECOVER and a new drawing from a
        /// template read a DXF through it.
        /// </summary>
        /// <param name="database">The drawing just read.</param>
        /// <param name="stop">What stops the reading anew of a drawing given its sections.</param>
        /// <returns>The drawing, read anew where a section or table was put in.</returns>
        internal static DxfDatabase AsAutoCadReads(DxfDatabase database, CancellationToken stop = default)
        {
            database = database.CompletedR12(stop);
            CadHeaderDefaults.Apply(database);
            return database;
        }
    }
}
