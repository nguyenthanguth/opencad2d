using System;
using System.Collections.Generic;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// The table of applications (APPID) of a drawing, which the library keeps no class for: what OpenCAD2D.Mgd reads and
    /// adds for a tool's <c>RegAppTable</c>.
    /// </summary>
    internal static class CadRegApps
    {
        /// <summary>The table itself; null for a drawing with none.</summary>
        internal static DxfDBObject Table(DxfDatabase drawing)
        {
            DxfItem table = drawing.File.TableItem("APPID");
            return table == null ? null : DxfDBObject.OfObject(table);
        }

        /// <summary>The names and records, in the order of the table.</summary>
        internal static IReadOnlyList<KeyValuePair<string, DxfDBObject>> Records(DxfDatabase drawing)
        {
            var records = new List<KeyValuePair<string, DxfDBObject>>();

            foreach (DxfItem item in drawing.File.TableItems("APPID"))
            {
                string name = Lisp.LispDrawing.NameOfRecord(item);

                if (!item.IsRemoved && name.Length > 0)
                {
                    records.Add(new KeyValuePair<string, DxfDBObject>(name, DxfDBObject.OfObject(item)));
                }
            }

            return records;
        }

        /// <summary>Adds an application, where the table has it not.</summary>
        internal static void Add(DxfDatabase drawing, string name) => drawing.File.EnsureApplication(name);
    }
}
