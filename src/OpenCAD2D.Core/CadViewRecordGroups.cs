using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// The groups of a VIEW or VPORT record by their codes, for what the library's records have no property for: the centre
    /// and height of a tiled viewport, the lens and clips of a view. For OpenCAD2D.Mgd.
    /// </summary>
    internal static class CadViewRecordGroups
    {
        // The names of a page setup, where a sheet's name goes among them.
        private static readonly int[] PlotOrder =
        {
            100,
            1,
            2,
            4,
            6,
            40,
            41,
            42,
            43,
            44,
            45,
            70,
            72,
            73,
            74,
            7,
            75,
            147,
            76,
            77,
            78,
        };

        /// <summary>The record of a name, or null: one look-up, where the library's <c>Has</c> and indexer are two.</summary>
        internal static DxfSymbolTableRecord Record(DxfSymbolTable table, string name) => table.Named(name);

        /// <summary>The value of a group of a record that is in a drawing; null where it has no such group.</summary>
        internal static string Get(DxfDBObject record, int code) => record.Item.File.ValueOf(record.Item, code)?.Trim();

        /// <summary>Writes groups into a record that is in a drawing, each where AutoCAD 2021 writes it.</summary>
        internal static void Set(DxfDBObject record, IEnumerable<KeyValuePair<int, string>> groups) =>
            record.Item.File.SetValues(
                record.Item,
                groups.ToList(),
                record switch
                {
                    DxfViewTableRecord => CadNamedViews.ViewRecordOrder,
                    DxfPlotSettings => PlotOrder,
                    _ => CadTiledViewports.Order,
                },
                false
            );
    }
}
