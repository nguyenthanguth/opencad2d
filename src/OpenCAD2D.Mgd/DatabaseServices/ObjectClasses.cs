using System;
using GeometryHelper.Dxf;
using OpenCAD2D.Runtime;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>One row of Tables/Classes.tsv that has a type of the library.</summary>
    internal sealed class ObjectClass
    {
        internal ObjectClass(Func<Database, ulong, DBObject> make, RXClass made)
        {
            Make = make;
            Class = made;
        }

        /// <summary>Gets what makes our wrapper of the class; null where none is made yet.</summary>
        internal Func<Database, ulong, DBObject> Make { get; }

        /// <summary>Gets the RXClass of the objects of the type, the one there is.</summary>
        internal RXClass Class { get; }

        internal string Name => Class.Name;

        /// <summary>Gets the name of the RXClass this one derives from.</summary>
        internal string Parent => Class.MyParent?.Name;
    }

    internal static partial class ObjectClasses
    {
        // The line of the type, else of the nearest type it derives from: DxfDBObject has one.
        internal static ObjectClass Of(Type type)
        {
            ObjectClass found;

            while (!ByType.TryGetValue(type, out found))
            {
                type = type.BaseType;
            }

            return found;
        }

        // The wrapper of an object of the drawing: of its own class, else of the nearest below it that has one (an attribute
        // definition is a DBText), else what every entity or every object has.
        internal static DBObject Wrap(Database database, ulong handle, DxfDBObject found)
        {
            // What the library has no type for is told by its DXF name.
            if (found is DxfUnknownEntity { DxfName: "REGION" })
            {
                return new Region(database, handle);
            }

            if (found is DxfUnknownEntity { DxfName: "MLINE" })
            {
                return new Mline(database, handle);
            }

            for (Type type = found.GetType(); type != typeof(object); type = type.BaseType)
            {
                if (ByType.TryGetValue(type, out ObjectClass line) && line.Make != null)
                {
                    return line.Make(database, handle);
                }
            }

            if (found is DxfEntity)
            {
                return new OtherEntity(database, handle);
            }

            return CadRecordType.Of(found) switch
            {
                "ACDBASSOCNETWORK" => new AssocNetwork(database, handle),
                "ACDBASSOCVARIABLE" => new AssocVariable(database, handle),
                "ACDBASSOC2DCONSTRAINTGROUP" => new Assoc2dConstraintGroup(database, handle),
                _ => new OtherObject(database, handle),
            };
        }
    }
}
