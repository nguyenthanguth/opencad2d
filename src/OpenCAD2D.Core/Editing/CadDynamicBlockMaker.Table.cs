using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Remote;

namespace OpenCAD2D
{
    /// <summary>
    /// The block properties table of a spec or a change, in the form <c>get_block</c> gives it: columns by property name, a
    /// row of cells for each, numbers in the block's units and angles in degrees. It is written through
    /// <see cref="CadBlockTableRequest"/>, as BTABLE's OK writes it.
    /// </summary>
    internal static partial class CadDynamicBlockMaker
    {
        private sealed class TableSpec
        {
            public string Name;
            public GeoPoint2? Location;
            public bool MustMatch;
            public List<string> Columns;
            public List<List<string>> Rows = new List<List<string>>();
            public Dictionary<string, string> Unmatched = new Dictionary<string, string>(StringComparer.Ordinal);
        }

        private static TableSpec ReadTable(object value, string where)
        {
            if (!(value is JsonObject o))
            {
                throw new ArgumentException(where + ": table is an object {columns, rows, ...}.");
            }

            CheckKeys(o, where, "name", "location", "mustMatch", "columns", "rows", "unmatched");
            var table = new TableSpec
            {
                Name = Text(o, "name", where),
                MustMatch = YesNo(o, "mustMatch", where) ?? false,
                Columns = ListOf(o, "columns", where, "property names") // not translated: what the MCP server and Remote read
                    .Select(item =>
                        item as string ?? throw new ArgumentException(where + ": columns is a list of property names.")
                    )
                    .ToList(),
            };

            if (o.Get("location") != null)
            {
                table.Location = Point(o, "location", where, "where its grip stands"); // not translated: what the MCP server and Remote read
            }

            foreach (object item in ListOf(o, "rows", where, "rows, a list of cells each")) // not translated: what the MCP server and Remote read
            {
                int number = table.Rows.Count + 1;

                if (!(item is JsonArray row) || row.Count != table.Columns.Count)
                {
                    throw new ArgumentException(
                        where
                            + ": Row "
                            + number
                            + " has "
                            + ((item as JsonArray)?.Count ?? 1)
                            + " cells for "
                            + table.Columns.Count
                            + " columns."
                    );
                }

                table.Rows.Add(row.Select(cell => Cell(cell, where + ": Row " + number)).ToList()); // not translated: what the MCP server and Remote read
            }

            if (o.Get("unmatched") != null)
            {
                if (!(o.Get("unmatched") is JsonObject defaults))
                {
                    throw new ArgumentException(where + ": unmatched is an object {column: value}.");
                }

                foreach (KeyValuePair<string, object> member in defaults.Members)
                {
                    table.Unmatched[member.Key] = Cell(member.Value, where + ": unmatched " + member.Key); // not translated: what the MCP server and Remote read
                }
            }

            return table;
        }

        // A number, a text, or null for an empty cell, as the table shows it.
        private static string Cell(object value, string where) =>
            value == null
                ? string.Empty
                : value as string
                    ?? (
                        value is bool
                            ? throw new ArgumentException(where + ": a cell is a number, a text or null.")
                            : Cell(AsNumber(value, where + ": a cell is a number, a text or null.")) // not translated: what the MCP server and Remote read
                    );

        // As the table shows the number (0.00001235, not 1.235E-05), so that one handed back is known; else to the last digit.
        private static string Cell(double number)
        {
            string shown = number.ToString("0.########", CultureInfo.InvariantCulture);
            return double.Parse(shown, CultureInfo.InvariantCulture) == number
                ? shown
                : number.ToString("R", CultureInfo.InvariantCulture);
        }

        /// <summary>Writes a table into a block, new or in the place of the one it has; refused where its Audit finds a fault.</summary>
        private static void WriteTable(DxfBlockTableRecord block, TableSpec table, string where)
        {
            if (table == null)
            {
                return;
            }

            double step = CadBlockAuthoring.ExtentOf(block) * 0.1;
            GeoPoint3 location = table.Location is GeoPoint2 at
                ? new GeoPoint3(at.X, at.Y, block.Origin.Z)
                : new GeoPoint3(block.Origin.X + step, block.Origin.Y + step, block.Origin.Z);

            // Decimal degrees, as every angle of a spec is.
            CadBlockTableRequest request = CadBlockTableRequest.Of(block, block.Name, location, 0)
                ?? throw new InvalidOperationException(
                    CadTexts.Format("cmd.dynamic-block-maker.the-blocks-table-cannot-be-read", where)
                );
            DxfBlockPropertiesTable now = block.BlockPropertiesTable;

            if (
                now != null
                && table.Location is GeoPoint2 moved
                && (moved - new GeoPoint2(request.Location.X, request.Location.Y)).Length > 1e-3
            )
            {
                throw new ArgumentException(where + ": the grip of a table is not moved; leave location as it is.");
            }

            // Two columns of one name are taken in the order given: the table's own first, then the parameters' and attributes'.
            var free = request.ColumnList.Concat(request.AvailableList).ToList();
            var columns = new List<CadBlockTableColumn>();

            foreach (string name in table.Columns)
            {
                if (columns.Exists(c => c.Name == name) && !free.Exists(c => c.Name == name))
                {
                    throw new ArgumentException(where + ": the column " + name + " is given twice.");
                }

                CadBlockTableColumn column = CadBlockTableRequest.Named(free, name);

                if (column == null)
                {
                    throw new ArgumentException(
                        where
                            + ": the block has no property "
                            + name
                            + " a column can take: it has "
                            + string.Join(", ", request.ColumnList.Concat(request.AvailableList).Select(c => c.Name))
                            + "."
                    );
                }

                free.Remove(column);
                columns.Add(column);
            }

            var defaults = new Dictionary<string, string>(StringComparer.Ordinal);

            foreach (string name in table.Unmatched.Keys.OrderBy(k => k, StringComparer.Ordinal))
            {
                // A column spelt as an earlier one is named with its count, as `unmatched` of the MCP server writes it.
                int place = 0;

                while (place < columns.Count && CadBlockTableRequest.KeyOf(columns, place) != name)
                {
                    place++;
                }

                CadBlockTableColumn column = (
                    place < columns.Count ? columns[place] : CadBlockTableRequest.Named(columns, name)
                ) ?? throw new ArgumentException(where + ": unmatched names " + name + ", which is not a column.");
                defaults[CadBlockTableRequest.KeyOf(columns, columns.IndexOf(column))] = table.Unmatched[name];
            }

            request.Replace(columns, table.Rows);
            request.MustMatch = table.MustMatch;
            request.Name = table.Name ?? request.Name;

            for (int i = 0; i < columns.Count; i++)
            {
                columns[i].DefaultValue = defaults.TryGetValue(CadBlockTableRequest.KeyOf(columns, i), out string given)
                    ? given
                    : string.Empty;
            }

            IReadOnlyList<CadBlockTableFault> faults = request.Audit();

            if (faults.Count > 0)
            {
                throw new InvalidOperationException(
                    where + ": " + string.Join(" ", faults.Take(6).Select(f => f.Message))
                );
            }

            request.Write(block);
        }
    }
}
