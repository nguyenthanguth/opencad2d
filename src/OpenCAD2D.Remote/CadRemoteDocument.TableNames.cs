using System;
using System.Collections.Generic;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D.Remote
{
    /// <summary>The names of the linetypes, text styles and dimension styles of the drawing, given to the objects read from it.</summary>
    public sealed partial class CadRemoteDocument
    {
        private readonly object _namesGate = new object();

        // The names the app's drawing had under a stamp, and for each table a small drawing of a record of each of its names,
        // made when an object that can take a name of it is read.
        private string _namesStamp;
        private JsonObject _namesAnswer;
        private readonly DxfDatabase[] _namesDrawings = new DxfDatabase[3];

        /// <summary>
        /// Gives the small drawing objects were read from a record of each linetype, text style and dimension style the app's
        /// drawing has, so that <c>line.Linetype = "DASHED"</c> is not refused on an object that does not use DASHED, as the
        /// library refuses a name its own drawing has no record of. A record is the name alone: what the object uses keeps its own,
        /// and the app keeps its own record when the object is written back. The answer does not carry the names but the stamp of
        /// them, and they are asked for (<see cref="RemoteOps.TableNames"/>) only when they are not those of the stamp held, so a
        /// read costs no more than before while the drawing's styles stay as they were. Only a table an object read can take a name
        /// of is given: the linetypes to all, the text styles to a text, an MTEXT or an INSERT (its attributes), the dimension
        /// styles to a dimension, a leader, a tolerance or an INSERT (a block can hold one). An app that sends no stamp (an older
        /// one) gives none.
        /// </summary>
        private void GiveNames(DxfDatabase source, string stamp, bool text, bool dimension)
        {
            if (stamp == null)
            {
                return;
            }

            bool held;

            lock (_namesGate)
            {
                held = string.Equals(stamp, _namesStamp, StringComparison.Ordinal);
            }

            JsonObject asked = held ? null : Ask(RemoteOps.TableNames);

            lock (_namesGate)
            {
                if (asked != null)
                {
                    _namesAnswer = asked;
                    _namesStamp = asked.GetString("stamp");
                    Array.Clear(_namesDrawings, 0, _namesDrawings.Length);
                }

                Give(source, 0, true);
                Give(source, 1, text);
                Give(source, 2, dimension);
            }
        }

        // Called under _namesGate: table 0 is the linetypes, 1 the text styles, 2 the dimension styles.
        private void Give(DxfDatabase source, int table, bool wanted)
        {
            if (!wanted)
            {
                return;
            }

            DxfDatabase drawing = _namesDrawings[table];

            if (drawing == null)
            {
                drawing = new DxfDatabase(RemoteFragment.Version);

                if (table == 0)
                {
                    AddNames(drawing.LinetypeTable, _namesAnswer.GetArray("linetypes"), n => new DxfLinetypeTableRecord
                    {
                        Name = n,
                    });
                }
                else if (table == 1)
                {
                    AddNames(
                        drawing.TextStyleTable,
                        _namesAnswer.GetArray("textStyles"),
                        n => new DxfTextStyleTableRecord { Name = n }
                    );
                }
                else
                {
                    AddNames(drawing.DimStyleTable, _namesAnswer.GetArray("dimStyles"), n => new DxfDimStyleTableRecord
                    {
                        Name = n,
                    });
                }

                _namesDrawings[table] = drawing;
            }

            source.Insert(GeoTransform3.Identity, drawing, true);
        }

        /// <summary>Adds a record of each name the table has none of; a name the library does not take (the app's drawing has it) is left out.</summary>
        private static void AddNames(DxfSymbolTable table, JsonArray names, Func<string, DxfSymbolTableRecord> record)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (DxfSymbolTableRecord have in table)
            {
                seen.Add(have.Name);
            }

            foreach (object item in names)
            {
                if (item is string name && seen.Add(name.Trim()))
                {
                    try
                    {
                        table.Add(record(name));
                    }
                    catch (ArgumentException) { }
                }
            }
        }
    }
}
