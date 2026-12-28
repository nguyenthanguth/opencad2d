using System;
using GeometryHelper.Dxf;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>One line of Tables/Classes.tsv.</summary>
    internal sealed class ObjectClass
    {
        internal ObjectClass(Func<Database, ulong, DBObject> make, string name, string dxfName, string parent)
        {
            Make = make;
            Name = name;
            DxfName = dxfName;
            Parent = parent;
        }

        /// <summary>Gets what makes our wrapper of the class; null where none is made yet.</summary>
        internal Func<Database, ulong, DBObject> Make { get; }

        internal string Name { get; }

        internal string DxfName { get; }

        /// <summary>Gets the name of the RXClass this one derives from.</summary>
        internal string Parent { get; }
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
            for (Type type = found.GetType(); type != typeof(object); type = type.BaseType)
            {
                if (ByType.TryGetValue(type, out ObjectClass line) && line.Make != null)
                {
                    return line.Make(database, handle);
                }
            }

            return found is DxfEntity ? new OtherEntity(database, handle) : new OtherObject(database, handle);
        }
    }
}
