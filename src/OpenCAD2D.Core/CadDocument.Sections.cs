using System.Threading;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>What a DXF is given on being read, as AutoCAD 2021 gives it on opening one.</summary>
    public sealed partial class CadDocument
    {
        /// <summary>
        /// A drawing just read from a DXF as AutoCAD 2021 reads it: one of R12 is brought to AutoCAD 2018
        /// (<see cref="CadR12"/>), one that cannot be and was written without the HEADER or BLOCKS section,
        /// the tables LTYPE, LAYER, STYLE, APPID or DIMSTYLE, or the dimension style Standard is given them, and the header
        /// values left out are AutoCAD's own (<see cref="CadHeaderDefaults"/>); the periodic and planar flags of its splines
        /// are settled (<see cref="CadSplines"/>). Open, RECOVER and a new drawing from a template read a DXF through it.
        /// </summary>
        /// <param name="database">The drawing just read.</param>
        /// <param name="stop">What stops the reading anew of a drawing given its sections.</param>
        /// <param name="asStored">Whether a drawing of R12 is left of R12, as what writes it back reads it.</param>
        /// <returns>The drawing, read anew where a section or table was put in.</returns>
        internal static DxfDatabase AsAutoCadReads(
            DxfDatabase database,
            CancellationToken stop = default,
            bool asStored = false
        )
        {
            bool headerless = !database.File.HasHeader;
            DxfDatabase read = asStored ? database : CadR12.AsCurrent(database, stop);
            database = read.CompletedR12(stop);
            CadR12.Carry(read, database);
            CadHeaderDefaults.Apply(database, headerless);
            CadSplines.AsRead(database);
            CadXrefLayers.FlagUnflagged(database);
            return database;
        }
    }
}
