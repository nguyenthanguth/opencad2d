using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using GeometryHelper.Dxf;
using OpenCAD2D.DatabaseServices;

namespace OpenCAD2D.Runtime
{
    // The classes OpenCAD2D knows, with AutoCAD 2021's names, DXF names, versions and parents, read from its class dictionary.
    internal static class RXClasses
    {
        private const string Dbx = "ObjectDBX Classes";

        private static readonly Dictionary<string, RXClass> ByName = new Dictionary<string, RXClass>(
            StringComparer.OrdinalIgnoreCase
        );

        private static readonly Dictionary<Type, RXClass> ByType = new Dictionary<Type, RXClass>();

        // As declared, a parent before its children.
        private static readonly List<RXClass> Declared = new List<RXClass>();

        // Entities OpenCAD2D has no name of AutoCAD's class for (a wipeout, a proxy): AcDbEntity, with their own DXF name.
        private static readonly ConcurrentDictionary<string, RXClass> Unnamed = new ConcurrentDictionary<
            string,
            RXClass
        >(StringComparer.Ordinal);

        static RXClasses()
        {
            Plain("AcRxObject", null, typeof(RXObject));
            Plain("AcRxClass", "AcRxObject", typeof(RXClass));
            Plain("AcRxDictionary", "AcRxObject", typeof(Dictionary));
            Plain("AcRxDynamicLinker", "AcRxObject", typeof(DynamicLinker));
            Plain("AcDbTransactionManager", "AcRxObject", typeof(TransactionManager));
            Plain("AcTransaction", "AcRxObject", typeof(OpenCloseTransaction));
            Plain("AcGiDrawable", "AcRxObject", null);
            Plain("AcDbObject", "AcGiDrawable", typeof(DBObject));
            Plain("AcDbEntity", "AcDbObject", typeof(Entity));
            Plain("AcDbCurve", "AcDbEntity", typeof(Curve));
            Plain("AcDbSymbolTable", "AcDbObject", typeof(SymbolTable));
            Plain("AcDbSymbolTableRecord", "AcDbObject", typeof(SymbolTableRecord));
            Db("AcDbBlockTable", "TABLE", "AcDbSymbolTable", typeof(BlockTable));
            Db("AcDbLayerTable", "TABLE", "AcDbSymbolTable", typeof(LayerTable));
            Db("AcDbBlockTableRecord", "BLOCK_RECORD", "AcDbSymbolTableRecord", typeof(BlockTableRecord));
            Db("AcDbLayerTableRecord", "LAYER", "AcDbSymbolTableRecord", typeof(LayerTableRecord));

            Db("AcDbLine", "LINE", "AcDbCurve", typeof(Line));
            Db("AcDbCircle", "CIRCLE", "AcDbCurve", typeof(Circle));
            Db("AcDbArc", "ARC", "AcDbCurve");
            Db("AcDbEllipse", "ELLIPSE", "AcDbCurve");
            Db("AcDbSpline", "SPLINE", "AcDbCurve");
            Db("AcDbHelix", "HELIX", "AcDbSpline", version: "26.0");
            Db("AcDbPolyline", "LWPOLYLINE", "AcDbCurve", version: "20.0");
            Db("AcDb2dPolyline", "POLYLINE", "AcDbCurve");
            Db("AcDb3dPolyline", "POLYLINE", "AcDbCurve");
            Db("AcDbRay", "RAY", "AcDbCurve", typeof(Ray));
            Db("AcDbXline", "XLINE", "AcDbCurve");
            Db("AcDbLeader", "LEADER", "AcDbCurve");
            Db("AcDbText", "TEXT", "AcDbEntity", typeof(DBText));
            Db("AcDbAttributeDefinition", "ATTDEF", "AcDbText");
            Db("AcDbAttribute", "ATTRIB", "AcDbText");
            Db("AcDbMText", "MTEXT", "AcDbEntity");
            Db("AcDbPoint", "POINT", "AcDbEntity", typeof(DBPoint));
            Db("AcDbSolid", "SOLID", "AcDbEntity", typeof(Solid));
            Db("AcDbTrace", "TRACE", "AcDbEntity");
            Db("AcDbFace", "3DFACE", "AcDbEntity");
            Db("AcDbHatch", "HATCH", "AcDbEntity", version: "20.0");
            Db("AcDbMLeader", "MULTILEADER", "AcDbEntity", version: "33.174", app: "ACDB_MLEADER_CLASS");
            Db("AcDbFcf", "TOLERANCE", "AcDbEntity");
            Plain("AcDbDimension", "AcDbEntity", null);
            Db("AcDbRotatedDimension", "DIMENSION", "AcDbDimension");
            Db("AcDbAlignedDimension", "DIMENSION", "AcDbDimension");
            Db("AcDb2LineAngularDimension", "DIMENSION", "AcDbDimension");
            Db("AcDb3PointAngularDimension", "DIMENSION", "AcDbDimension");
            Db("AcDbRadialDimension", "DIMENSION", "AcDbDimension");
            Db("AcDbDiametricDimension", "DIMENSION", "AcDbDimension");
            Db("AcDbOrdinateDimension", "DIMENSION", "AcDbDimension");
            Db("AcDbArcDimension", "ARC_DIMENSION", "AcDbDimension", version: "25.20");
            Db("AcDbRadialDimensionLarge", "LARGE_RADIAL_DIMENSION", "AcDbDimension", version: "25.20");
            Db("AcDbBlockReference", "INSERT", "AcDbEntity");
            Db("AcDbMInsertBlock", "INSERT", "AcDbBlockReference");
            Db("AcDbTable", "ACAD_TABLE", "AcDbBlockReference", version: "25.20");
            Db("AcDbViewport", "VIEWPORT", "AcDbEntity");
            Db("AcDbMline", "MLINE", "AcDbEntity");
            Db("AcDbShape", "SHAPE", "AcDbEntity");
            Db("AcDbRasterImage", "IMAGE", "AcDbEntity");
            Db("AcDbOle2Frame", "OLE2FRAME", "AcDbEntity");
            Plain("AcDbUnderlayReference", "AcDbEntity", null);
            Db("AcDbPdfReference", "PDFUNDERLAY", "AcDbUnderlayReference", version: "26.0");
            Db("AcDbDwfReference", "DWFUNDERLAY", "AcDbUnderlayReference", version: "26.0");
            Db("AcDbDgnReference", "DGNUNDERLAY", "AcDbUnderlayReference", version: "26.0");
            Db("AcDb3dSolid", "3DSOLID", "AcDbEntity");
            Db("AcDbRegion", "REGION", "AcDbEntity");
            Db("AcDbBody", "BODY", "AcDbEntity");
            Db("AcDbSubDMesh", "MESH", "AcDbEntity", version: "29.0");
            Db("AcDbSequenceEnd", "SEQEND", "AcDbEntity");
            Plain("AcDbVertex", "AcDbEntity", null);
            Db("AcDb2dVertex", "VERTEX", "AcDbVertex");
            Db("AcDb3dPolylineVertex", "VERTEX", "AcDbVertex");
            Db("AcDbPolyFaceMeshVertex", "VERTEX", "AcDbVertex");
            Db("AcDbPolygonMeshVertex", "VERTEX", "AcDbVertex");
            Db("AcDbFaceRecord", "VERTEX", "AcDbVertex");
            Db("AcDbPolyFaceMesh", "POLYLINE", "AcDbEntity");
            Db("AcDbPolygonMesh", "POLYLINE", "AcDbEntity");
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

        // The class of an object of a drawing.
        internal static RXClass Of(DxfDBObject found) =>
            found switch
            {
                DxfEntity entity => NameOf(entity) is string name ? Named(name) : Other(entity.DxfName),
                DxfBlockTable => Named("AcDbBlockTable"),
                DxfLayerTable => Named("AcDbLayerTable"),
                DxfBlockTableRecord => Named("AcDbBlockTableRecord"),
                DxfLayerTableRecord => Named("AcDbLayerTableRecord"),
                _ => Named("AcDbObject"),
            };

        private static string NameOf(DxfEntity entity) =>
            entity switch
            {
                DxfRotatedDimension => "AcDbRotatedDimension",
                DxfAlignedDimension => "AcDbAlignedDimension",
                DxfLineAngularDimension2 => "AcDb2LineAngularDimension",
                DxfPoint3AngularDimension => "AcDb3PointAngularDimension",
                DxfRadialDimension => "AcDbRadialDimension",
                DxfDiametricDimension => "AcDbDiametricDimension",
                DxfOrdinateDimension => "AcDbOrdinateDimension",
                DxfArcDimension => "AcDbArcDimension",
                DxfRadialDimensionLarge => "AcDbRadialDimensionLarge",
                DxfMInsertBlock => "AcDbMInsertBlock",
                DxfTable => "AcDbTable",
                DxfPolyline2d => "AcDb2dPolyline",
                DxfPolyline3d => "AcDb3dPolyline",
                DxfPolyFaceMesh => "AcDbPolyFaceMesh",
                DxfPolygonMesh => "AcDbPolygonMesh",
                DxfVertex2d => "AcDb2dVertex",
                DxfPolylineVertex3d => "AcDb3dPolylineVertex",
                DxfPolyFaceMeshVertex => "AcDbPolyFaceMeshVertex",
                DxfPolygonMeshVertex => "AcDbPolygonMeshVertex",
                DxfFaceRecord => "AcDbFaceRecord",
                _ => entity.DxfName switch
                {
                    "LINE" => "AcDbLine",
                    "CIRCLE" => "AcDbCircle",
                    "ARC" => "AcDbArc",
                    "ELLIPSE" => "AcDbEllipse",
                    "SPLINE" => "AcDbSpline",
                    "HELIX" => "AcDbHelix",
                    "LWPOLYLINE" => "AcDbPolyline",
                    "RAY" => "AcDbRay",
                    "XLINE" => "AcDbXline",
                    "LEADER" => "AcDbLeader",
                    "TEXT" => "AcDbText",
                    "ATTDEF" => "AcDbAttributeDefinition",
                    "ATTRIB" => "AcDbAttribute",
                    "MTEXT" => "AcDbMText",
                    "POINT" => "AcDbPoint",
                    "SOLID" => "AcDbSolid",
                    "TRACE" => "AcDbTrace",
                    "3DFACE" => "AcDbFace",
                    "HATCH" => "AcDbHatch",
                    "MULTILEADER" => "AcDbMLeader",
                    "TOLERANCE" => "AcDbFcf",
                    "INSERT" => "AcDbBlockReference",
                    "VIEWPORT" => "AcDbViewport",
                    "MLINE" => "AcDbMline",
                    "SHAPE" => "AcDbShape",
                    "IMAGE" => "AcDbRasterImage",
                    "OLE2FRAME" => "AcDbOle2Frame",
                    "PDFUNDERLAY" => "AcDbPdfReference",
                    "DWFUNDERLAY" => "AcDbDwfReference",
                    "DGNUNDERLAY" => "AcDbDgnReference",
                    "3DSOLID" => "AcDb3dSolid",
                    "REGION" => "AcDbRegion",
                    "BODY" => "AcDbBody",
                    "MESH" => "AcDbSubDMesh",
                    "SEQEND" => "AcDbSequenceEnd",
                    _ => null,
                },
            };

        private static RXClass Other(string dxfName) =>
            Unnamed.GetOrAdd(dxfName, n => new RXClass(
                "AcDbEntity",
                n,
                Dbx,
                new Version(19, 0, 0, 0),
                Named("AcDbEntity"),
                typeof(Entity)
            ));

        private static void Plain(string name, string parent, Type type) =>
            Add(name, string.Empty, string.Empty, new Version(0, 0, 0, 0), parent, type);

        private static void Db(
            string name,
            string dxfName,
            string parent,
            Type type = null,
            string version = "19.0",
            string app = Dbx
        ) => Add(name, dxfName, app, Version.Parse(version + ".0.0"), parent, type);

        private static void Add(string name, string dxfName, string app, Version version, string parent, Type type)
        {
            var added = new RXClass(name, dxfName, app, version, parent == null ? null : ByName[parent], type);
            ByName.Add(name, added);
            Declared.Add(added);

            if (type != null)
            {
                ByType.Add(type, added);
            }
        }
    }
}
