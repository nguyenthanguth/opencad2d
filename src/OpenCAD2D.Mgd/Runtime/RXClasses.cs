using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using GeometryHelper.Dxf;
using OpenCAD2D.DatabaseServices;

namespace OpenCAD2D.Runtime
{
    // The classes OpenCAD2D knows, one RXClass for each row of Tables/Classes.tsv (Declare, made by the generator).
    internal static partial class RXClasses
    {
        private static readonly Dictionary<string, RXClass> ByName = new Dictionary<string, RXClass>(
            StringComparer.OrdinalIgnoreCase
        );

        private static readonly Dictionary<Type, RXClass> ByType = new Dictionary<Type, RXClass>();

        // The classes of entities the library has no type of, by the name a DXF writes them under.
        private static readonly Dictionary<string, RXClass> ToldByDxfName = new Dictionary<string, RXClass>(
            StringComparer.Ordinal
        );

        // As declared, a parent before its children.
        private static readonly List<RXClass> Declared = new List<RXClass>();

        // Entities OpenCAD2D has no name of AutoCAD's class for (a light, a surface): AcDbEntity, with their own DXF name.
        private static readonly ConcurrentDictionary<string, RXClass> Unnamed = new ConcurrentDictionary<
            string,
            RXClass
        >(StringComparer.Ordinal);

        // AcDbEntity, which an entity of no type of the library has.
        private static readonly RXClass AcDbEntity;

        // What an object of no type of the library has, but a scale.
        private static readonly RXClass AcDbObject;

        private static readonly RXClass AcDbScale;

        static RXClasses()
        {
            Declare();

            // Of another namespace than the wrappers, whose names alone the table has.
            ByType.Add(typeof(GraphicsInterface.Drawable), Named("AcGiDrawable"));
            ByType.Add(typeof(GraphicsInterface.DrawableOverrule), Named("AcGiDrawableOverrule"));
            ByType.Add(typeof(ObjectOverrule), Named("AcDbObjectOverrule"));
            ByType.Add(typeof(TransformOverrule), Named("AcDbTransformOverrule"));
            ByType.Add(typeof(GeometryOverrule), Named("AcDbGeometryOverrule"));
            ByType.Add(typeof(PropertiesOverrule), Named("AcDbPropertiesOverrule"));
            ByType.Add(typeof(OsnapOverrule), Named("AcDbOsnapOverrule"));
            ByType.Add(typeof(GripOverrule), Named("AcDbGripOverrule"));
            ByType.Add(typeof(HighlightOverrule), Named("AcDbHighlightOverrule"));
            ByType.Add(typeof(VisibilityOverrule), Named("AcDbVisibilityOverrule"));
            ByType.Add(typeof(MultiModesGripPE), Named("AcDbMultiModesGripPE"));
            AcDbEntity = Named("AcDbEntity");
            AcDbObject = Named("AcDbObject");
            AcDbScale = Named("AcDbScale");
        }

        internal static IEnumerable<RXClass> All => Declared;

        internal static RXClass Named(string name) => ByName[name];

        // The class of a .NET type: that of its nearest base that has one, as for a class a tool derives from one of ours.
        internal static RXClass Of(Type type)
        {
            for (Type at = type; at != null; at = at.BaseType)
            {
                if (ByType.TryGetValue(at, out RXClass found))
                {
                    return found;
                }
            }

            return null;
        }

        // The class of an object of a drawing; nothing is made at a call but the first of an entity of a class of no name.
        // Asked of every entity a tool walks, so the DXF name is read only where the library has no type for the entity:
        // what the classes told by their names are read as (DxfUnknownEntity). A scale has a type of the library that the
        // reader does not give it: a drawing's is an object of no type, told by its record.
        internal static RXClass Of(DxfDBObject found)
        {
            if (found == null)
            {
                return Named("AcDbObject");
            }

            RXClass made = ObjectClasses.Of(found.GetType()).Class;

            if (!ReferenceEquals(made, AcDbEntity))
            {
                if (!ReferenceEquals(made, AcDbObject))
                {
                    return made;
                }

                // Objects the library has no type for that are told by their names.
                string record = CadRecordType.Of(found);
                return record switch
                {
                    "SCALE" => AcDbScale,
                    "ACDBASSOCACTION" => Named("AcDbAssocAction"),
                    "ACDBASSOCNETWORK" => Named("AcDbAssocNetwork"),
                    "ACDBASSOCVARIABLE" => Named("AcDbAssocVariable"),
                    "ACDBASSOC2DCONSTRAINTGROUP" => Named("AcDbAssoc2dConstraintGroup"),
                    _ => made,
                };
            }

            string dxfName = ((DxfEntity)found).DxfName;
            return ToldByDxfName.TryGetValue(dxfName, out RXClass told) ? told : Other(dxfName);
        }

        private static RXClass Other(string dxfName) =>
            Unnamed.GetOrAdd(dxfName, n => new RXClass(
                AcDbEntity.Name,
                n,
                "ObjectDBX Classes",
                new Version(19, 0, 0, 0),
                0,
                AcDbEntity,
                typeof(DatabaseServices.Entity)
            ));

        private static void Add(
            string name,
            string dxfName,
            string app,
            string version,
            int flags,
            string parent,
            Type type
        )
        {
            RXClass above = parent == null ? null : ByName[parent];
            var added = new RXClass(name, dxfName, app, Version.Parse(version), flags, above, type);
            ByName.Add(name, added);
            Declared.Add(added);

            if (type != null)
            {
                ByType.Add(type, added);
            }
        }
    }
}
