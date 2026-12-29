using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>
    /// The applications a drawing knows, as AutoCAD's <c>RegAppTable</c>: extended data is kept under a name of this table.
    /// </summary>
    public sealed class RegAppTable : SymbolTable
    {
        internal RegAppTable(Database database, ulong handle)
            : base(database, handle) { }

        private IReadOnlyList<KeyValuePair<string, DxfDBObject>> Applications => CadRegApps.Records(Home.Drawing);

        private protected override bool Holds(string name) => Applications.Any(a => Same(a.Key, name));

        private protected override ObjectId IdNamed(string name) =>
            Home.IdOf(Applications.First(a => Same(a.Key, name)).Value);

        private protected override bool HoldsRecord(ulong handle) => Applications.Any(a => Is(a.Value, handle));

        private protected override ObjectId[] Ids() => Applications.Select(a => Home.IdOf(a.Value)).ToArray();

        private protected override void Put(SymbolTableRecord record)
        {
            if (!(record is RegAppTableRecord added))
            {
                throw new Exception(ErrorStatus.NotThatKindOfClass);
            }

            Home.Register(added);
        }

        private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        internal static bool Is(DxfDBObject record, ulong handle) =>
            ulong.TryParse(record.Handle, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ulong number)
            && number == handle;
    }

    /// <summary>One application of a drawing, as AutoCAD's <c>RegAppTableRecord</c>.</summary>
    public class RegAppTableRecord : SymbolTableRecord
    {
        // The name before the record is in a drawing.
        private string _name = string.Empty;

        /// <summary>Makes a record with no name, in no drawing: <see cref="SymbolTable.Add"/> puts it in one.</summary>
        public RegAppTableRecord()
            : base((DxfSymbolTableRecord)null) { }

        internal RegAppTableRecord(Database database, ulong handle)
            : base(database, handle) { }

        private protected override string Named
        {
            get =>
                Home == null
                    ? _name
                    : CadRegApps.Records(Home.Drawing).FirstOrDefault(a => RegAppTable.Is(a.Value, Number)).Key
                        ?? string.Empty;
            set
            {
                RequireWrite();

                if (Home != null)
                {
                    throw new Exception(ErrorStatus.NotImplementedYet, "An application of a drawing keeps its name.");
                }

                _name = value;
            }
        }
    }
}
