using System;
using System.Collections.Generic;
using System.Globalization;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D.Lisp
{
    /// <summary>
    /// The entities of the object model: the value of an entity and its interface (D212), what every record, block and entity
    /// has (<c>Handle</c>, <c>ObjectName</c>, <c>ObjectID</c>, <c>OwnerID</c>), what every entity has (layer, color, linetype,
    /// scale, lineweight, visibility, true color, <c>Delete</c>, <c>GetBoundingBox</c>), and the change of an entity through the
    /// session as <c>entmod</c> makes one, in the undo step of the evaluation (D216, D217, D218, D223, D226).
    /// </summary>
    internal sealed partial class LispActiveX
    {
        #region Values of entities

        /// <summary>The value of an object of a handle: an entity, or the record or block that has the handle; an entity erased is still given one (its use is the error).</summary>
        internal LispVlaObject Wrap(string handle)
        {
            string now = State.Resolve(handle);
            DxfItem item = LispDrawing.FindItem(Document, now);

            // A symbol table is no object of ActiveX by its name (AutoCAD 2021 gives nil).
            if (item == null || item.Type == "TABLE")
            {
                return null;
            }

            // The BLOCK that opens a block definition, which tblobjname names, stands for the block.
            if (item.Type == "BLOCK")
            {
                foreach (DxfTypedValue group in item.Groups)
                {
                    if (group.TypeCode == 2 && Document.Database.BlockTable.Has(group.Value.Trim()))
                    {
                        return WrapRecord(Document.Database.BlockTable[group.Value.Trim()]);
                    }
                }
            }

            switch (item.Type)
            {
                case "BLOCK_RECORD":
                case "LAYER":
                case "STYLE":
                case "LTYPE":
                case "DIMSTYLE":
                    DxfSymbolTableRecord record = FindRecord(now);

                    if (record != null)
                    {
                        return WrapRecord(record);
                    }

                    break;
            }

            if (IsNonEntityObject(now, item))
            {
                return Make(LispVlaKind.Object, ObjectInterfaceOf(item), item.Handle);
            }

            return WrapEntity(item);
        }

        private bool IsNonEntityObject(string handle, DxfItem item)
        {
            DxfFile file = Document.Database.File;

            if (file.HoldsObjects && file.ObjectItem(handle) != null)
            {
                return true;
            }

            switch ((item.Type ?? "").ToUpperInvariant())
            {
                case "UCS":
                case "VIEW":
                case "VPORT":
                case "APPID":
                case "SEQEND":
                case "ENDBLK":
                case "BLOCK":
                case "BLOCK_RECORD":
                case "LAYER":
                case "STYLE":
                case "LTYPE":
                case "DIMSTYLE":
                    return true;
                default:
                    return false;
            }
        }

        private static string ObjectInterfaceOf(DxfItem item)
        {
            switch ((item.Type ?? "").ToUpperInvariant())
            {
                case "DICTIONARY":
                case "ACDBDICTIONARYWDFLT":
                    return "IAcadDictionary";
                case "XRECORD":
                    return "IAcadXRecord";
                case "LAYOUT":
                    return "IAcadLayout";
                case "UCS":
                    return "IAcadUCS";
                case "VIEW":
                    return "IAcadView";
                case "VPORT":
                    return "IAcadViewport";
                case "APPID":
                    return "IAcadRegisteredApplication";
                case "GROUP":
                    return "IAcadGroup";
                case "PLOTSETTINGS":
                    return "IAcadPlotConfiguration";
                default:
                    return "IAcadObject";
            }
        }

        /// <summary>The value of an entity of a record, with the interface its type has (D212).</summary>
        internal LispVlaObject WrapEntity(DxfItem item) => Make(LispVlaKind.Entity, InterfaceOf(item), item.Handle);

        /// <summary>The interface an entity has by its DXF type (D212); the dimensions by their kind, any entity of no interface of its own IAcadEntity.</summary>
        internal static string InterfaceOf(DxfItem item)
        {
            switch ((item.Type ?? "").ToUpperInvariant())
            {
                case "LINE":
                    return "IAcadLine";
                case "CIRCLE":
                    return "IAcadCircle";
                case "ARC":
                    return "IAcadArc";
                case "ELLIPSE":
                    return "IAcadEllipse";
                case "LWPOLYLINE":
                    return "IAcadLWPolyline";
                case "POLYLINE":
                    DxfEntity polyline = DxfEntity.Of(item);
                    return polyline is DxfPolyline3d ? "IAcad3DPolyline"
                        : polyline is DxfPolyFaceMesh ? "IAcadPolyfaceMesh"
                        : polyline is DxfPolygonMesh ? "IAcadPolygonMesh"
                        : "IAcadPolyline";
                case "SPLINE":
                    return "IAcadSpline";
                case "POINT":
                    return "IAcadPoint";
                case "TEXT":
                    return "IAcadText";
                case "MTEXT":
                    return "IAcadMText";
                case "INSERT":
                    return DxfEntity.Of(item) is DxfMInsertBlock ? "IAcadMInsertBlock" : "IAcadBlockReference";
                case "ATTRIB":
                    return "IAcadAttributeReference";
                case "ATTDEF":
                    return "IAcadAttribute";
                case "HATCH":
                    return "IAcadHatch";
                case "DIMENSION":
                    return DimensionInterface(DxfEntity.Of(item));
                case "LEADER":
                    return "IAcadLeader";
                case "MULTILEADER":
                    return "IAcadMLeader";
                case "SOLID":
                    return "IAcadSolid";
                case "3DFACE":
                    return "IAcad3DFace";
                case "XLINE":
                    return "IAcadXline";
                case "RAY":
                    return "IAcadRay";
                case "TABLE":
                    return "IAcadTable";
                case "VIEWPORT":
                    return "IAcadPViewport";
                case "IMAGE":
                    return "IAcadRasterImage";
                case "WIPEOUT":
                    return "IAcadWipeout";
                case "REGION":
                    return "IAcadRegion";
                case "MLINE":
                    return "IAcadMLine";
                case "TOLERANCE":
                    return "IAcadTolerance";
                case "OLE2FRAME":
                    return "IAcadOle";
                case "SHAPE":
                    return "IAcadShape";
                case "TRACE":
                    return "IAcadTrace";
                default:
                    return "IAcadEntity";
            }
        }

        private static string DimensionInterface(DxfEntity entity)
        {
            switch (entity)
            {
                case DxfRotatedDimension _:
                    return "IAcadDimRotated";
                case DxfAlignedDimension _:
                    return "IAcadDimAligned";
                case DxfLineAngularDimension2 _:
                    return "IAcadDimAngular";
                case DxfPoint3AngularDimension _:
                    return "IAcadDim3PointAngular";
                case DxfRadialDimension _:
                    return "IAcadDimRadial";
                case DxfDiametricDimension _:
                    return "IAcadDimDiametric";
                case DxfOrdinateDimension _:
                    return "IAcadDimOrdinate";
                case DxfArcDimension _:
                    return "IAcadDimArcLength";
                case DxfRadialDimensionLarge _:
                    return "IAcadDimRadialLarge";
                default:
                    return "IAcadEntity";
            }
        }

        /// <summary>The record of the entity a value stands for, by the handle it has now; null where it is erased.</summary>
        internal DxfItem FindItemOf(LispVlaObject target) => LispDrawing.FindItem(Document, State.Resolve(target.Key));

        /// <summary>The record of the entity a value stands for; <c>Automation Error. Object was erased</c> where it is gone (D217).</summary>
        internal DxfItem ItemOf(LispVlaObject target) => FindItemOf(target) ?? throw Automation("Object was erased");

        /// <summary>The entity a value stands for.</summary>
        internal DxfEntity EntityOf(LispVlaObject target) =>
            DxfEntity.Of(ItemOf(target)) ?? throw Automation("Object was erased");

        /// <summary>
        /// <c>vlax-ename->vla-object</c>: the value of the object an entity name has: an entity, or the block or table record
        /// <c>tblobjname</c> gave the name of. One value per object while it is not released.
        /// </summary>
        internal LispVlaObject OfName(LispEntityName name) => Wrap(name.Handle);

        /// <summary>The name of the object of a value (<c>vlax-vla-object->ename</c>), even where it is erased; null for an object that has none (the application, the document, a collection, a selection set, a color).</summary>
        internal LispEntityName NameOf(LispVlaObject target)
        {
            switch (target.Kind)
            {
                case LispVlaKind.Entity:
                case LispVlaKind.Object:
                    return new LispEntityName(State.Resolve(target.Key));
                case LispVlaKind.Block:
                case LispVlaKind.Record:
                    return new LispEntityName(target.Key);
                default:
                    return null;
            }
        }

        #endregion

        #region Changing an entity

        /// <summary>
        /// Changes an entity through the session, as <c>entmod</c> does (D226): the evaluation's undo step first, then an edit
        /// of the drawing that the canvas redraws. An entity on a locked layer is refused (D217). A change the entity does not
        /// take is the error <c>Automation Error. </c> and the reason.
        /// </summary>
        internal void ChangeEntity(LispVlaObject target, string property, Action<DxfEntity> change)
        {
            DxfItem item = ItemOf(target);
            RefuseLocked(item);

            // An attribute lives on its parent INSERT: route edits through the INSERT so the undo record,
            // lock check and canvas redraw apply to the INSERT that owns it.
            if (item.Type == "ATTRIB")
            {
                string attribHandle = item.Handle;
                string ownerHandle = OwnerHandleOf(target);
                LispVlaObject owner = string.IsNullOrEmpty(ownerHandle) ? null : Wrap(ownerHandle);

                if (owner != null && owner.Kind == LispVlaKind.Entity)
                {
                    ChangeEntity(owner, property, _ =>
                        change(DxfEntity.Of(LispDrawing.FindItem(Document, attribHandle)))
                    );
                    return;
                }
            }

            string handle = item.Handle;
            bool inSpace = Document.FindEntity(handle) != null;
            string failure = null;
            Session.OpenLispStep();
            Session.HoldLispStep();
            CadEditResult result = Session.Apply(
                "ACTIVEX",
                inSpace
                    ? new[] { new CadEditRecord(CadEditRecordKind.PropertyChanged, handle, property, null, null) }
                    : null,
                s =>
                {
                    if (s.IsHandled(handle))
                    {
                        return;
                    }

                    DxfItem now = LispDrawing.FindItem(s.Document, handle);

                    try
                    {
                        change(DxfEntity.Of(now));
                    }
                    catch (Exception exception)
                        when (exception is ArgumentException
                            || exception is InvalidOperationException
                            || exception is KeyNotFoundException
                        )
                    {
                        failure = exception.Message;
                    }
                }
            );

            if (failure != null)
            {
                throw Automation(failure);
            }

            if (!result.Succeeded)
            {
                throw Automation(result.Message);
            }
        }

        /// <summary>Sets the color of an entity; by layer takes group 62 out as the entity had none (AutoCAD 2021, GUI g2: <c>(vla-put-Color o 256)</c> leaves no 62).</summary>
        private static void SetColor(DxfEntity entity, DxfColor color)
        {
            entity.Color = color;

            if (color.IsByLayer)
            {
                entity.Item.Colour = null;
            }
        }

        /// <summary>An entity on a locked layer is not changed: <c>Automation Error. On locked layer</c> (D217).</summary>
        private void RefuseLocked(DxfItem item)
        {
            if (IsOnLockedLayer(item))
            {
                throw Automation("On locked layer");
            }
        }

        private bool IsOnLockedLayer(DxfItem item)
        {
            DxfEntity entity = DxfEntity.Of(item);
            DxfLayerTable layers = Document.Database.LayerTable;
            return entity != null && layers.Has(entity.Layer) && layers[entity.Layer].IsLocked;
        }

        /// <summary><c>vlax-write-enabled-p</c>: T of an object that is there and not on a locked layer.</summary>
        internal bool IsWritable(LispVlaObject target) => !IsErased(target) && !IsLockedObject(target);

        private bool IsLockedObject(LispVlaObject target)
        {
            DxfItem item = target.Kind == LispVlaKind.Entity ? FindItemOf(target) : null;
            return item != null && IsOnLockedLayer(item);
        }

        private string LayerNamed(string name)
        {
            DxfLayerTable layers = Document.Database.LayerTable;
            return layers.Has(name) ? layers[name].Name : throw Automation("Key not found");
        }

        private string LinetypeNamed(string name)
        {
            if (string.Equals(name, "ByLayer", StringComparison.OrdinalIgnoreCase))
            {
                return "ByLayer";
            }

            if (string.Equals(name, "ByBlock", StringComparison.OrdinalIgnoreCase))
            {
                return "ByBlock";
            }

            DxfLinetypeTable linetypes = Document.Database.LinetypeTable;
            return CadLinetypes.CanBeGiven(Document.Database, name)
                ? linetypes[name].Name
                : throw Automation("Key not found");
        }

        #endregion

        #region Registration

        private void RegisterEntityMembers()
        {
            Func<LispVlaObject, bool> common = OfKinds(
                LispVlaKind.Block,
                LispVlaKind.Record,
                LispVlaKind.Entity,
                LispVlaKind.Object
            );
            Func<LispVlaObject, bool> entity = OfKinds(LispVlaKind.Entity);

            Property("Document", common, o => DocumentObject);
            Property("Handle", common, o => HandleOf(o));
            Property("ObjectName", common, o => ObjectNameOf(o));
            Property("ObjectID", common, o => Whole(HandleNumber(HandleOf(o))));
            Property("OwnerID", common, o => Whole(HandleNumber(OwnerHandleOf(o))));

            Property(
                "Layer",
                entity,
                o => EntityOf(o).Layer,
                LispAxType.String,
                (o, v) =>
                {
                    string layer = LayerNamed((string)v);
                    ChangeEntity(o, "Layer", e => e.Layer = layer);
                }
            );
            Property(
                "Color",
                entity,
                o => EntityOf(o).ColorIndex,
                LispAxType.Int,
                (o, v) =>
                {
                    int index = (int)v;

                    if (index < 0 || index > 256)
                    {
                        throw Automation("Invalid argument color in IAcadEntity::put_Color");
                    }

                    DxfColor color = ColorOfIndex(index);
                    ChangeEntity(o, "Color", e => SetColor(e, color));
                }
            );
            Property(
                "Linetype",
                entity,
                o => EntityOf(o).Linetype,
                LispAxType.String,
                (o, v) =>
                {
                    string linetype = LinetypeNamed((string)v);
                    ChangeEntity(o, "Linetype", e => e.Linetype = linetype);
                }
            );
            Property(
                "LinetypeScale",
                entity,
                o => EntityOf(o).LinetypeScale,
                LispAxType.Double,
                (o, v) =>
                {
                    double scale = (double)v;

                    if (!(scale > 0.0) || double.IsInfinity(scale))
                    {
                        throw Automation("Invalid argument");
                    }

                    ChangeEntity(o, "Linetype scale", e => e.LinetypeScale = scale);
                }
            );
            Property(
                "Lineweight",
                entity,
                o => (int)EntityOf(o).LineWeight,
                LispAxType.Int,
                (o, v) =>
                {
                    if (!Enum.IsDefined(typeof(DxfLineWeight), (int)v))
                    {
                        throw Automation("Invalid argument");
                    }

                    ChangeEntity(o, "Lineweight", e => e.LineWeight = (DxfLineWeight)(int)v);
                }
            );
            Property(
                "Visible",
                entity,
                o => EntityOf(o).Visible,
                LispAxType.Bool,
                (o, v) => ChangeEntity(o, "Visible", e => e.Visible = (bool)v)
            );
            Property(
                "TrueColor",
                entity,
                o => ColorObject(EntityOf(o).Color),
                LispAxType.Object,
                (o, v) =>
                {
                    var given = (LispVlaObject)v;

                    if (given.Kind != LispVlaKind.Color)
                    {
                        throw Mismatch();
                    }

                    EnsureLive(given);
                    DxfColor color = ((LispAxColor)given.State).Color;
                    ChangeEntity(o, "Color", e => SetColor(e, color));
                }
            );

            Method("Delete", entity, 0, NoParameters, (o, a) => Delete(o));
            Method("Erase", entity, 0, NoParameters, (o, a) => Delete(o));
            Method("Update", entity, 0, NoParameters, (o, a) => null);
            Method("Highlight", entity, 1, new[] { LispAxType.Bool }, (o, a) => null);
            Method("GetBoundingBox", entity, 2, new[] { LispAxType.Symbol, LispAxType.Symbol }, (o, a) =>
                BoundingBox(o, (LispSymbol)a[0], (LispSymbol)a[1])
            );
            Method("Move", entity, 2, new[] { LispAxType.Point, LispAxType.Point }, (o, a) =>
                MoveEntity(o, ToPoint(a[0]), ToPoint(a[1]))
            );
            Method("Copy", entity, 0, NoParameters, (o, a) => CopyEntity(o));
            Method("Rotate", entity, 2, new[] { LispAxType.Point, LispAxType.Double }, (o, a) =>
                RotateEntity(o, ToPoint(a[0]), Finite(a[1]))
            );
            Method("ScaleEntity", entity, 2, new[] { LispAxType.Point, LispAxType.Double }, (o, a) =>
                ScaleEntity(o, ToPoint(a[0]), Positive(a[1]))
            );
            Method("Mirror", entity, 2, new[] { LispAxType.Point, LispAxType.Point }, (o, a) =>
                MirrorEntity(o, ToPoint(a[0]), ToPoint(a[1]))
            );
            Method("TransformBy", entity, 1, new[] { LispAxType.Matrix }, (o, a) =>
                TransformEntity(o, (GeoTransform3)a[0], "Transform", null)
            );
            Method("IntersectWith", entity, 2, new[] { LispAxType.Object, LispAxType.Int }, (o, a) =>
                IntersectEntity(o, (LispVlaObject)a[0], (int)a[1])
            );

            Func<LispVlaObject, bool> offsettable = OfInterfaces(
                "IAcadArc",
                "IAcadCircle",
                "IAcadEllipse",
                "IAcadLine",
                "IAcadLWPolyline",
                "IAcadPolyline",
                "IAcadSpline",
                "IAcadXline"
            );
            Method("Offset", offsettable, 1, new[] { LispAxType.Double }, (o, a) =>
                OffsetEntity(o, NonZeroFinite(a[0]))
            );

            Func<LispVlaObject, bool> explodable = OfInterfaces(
                "IAcad3DPolyline",
                "IAcadBlockReference",
                "IAcadExternalReference",
                "IAcadLWPolyline",
                "IAcadMInsertBlock",
                "IAcadPolygonMesh",
                "IAcadPolyline",
                "IAcadRegion"
            );
            Method("Explode", explodable, 0, NoParameters, (o, a) => ExplodeEntity(o));
        }

        private string HandleOf(LispVlaObject target) =>
            target.Kind == LispVlaKind.Entity || target.Kind == LispVlaKind.Object
                ? ItemOf(target).Handle
                : RecordOf(target).Handle;

        private string OwnerHandleOf(LispVlaObject target)
        {
            if (target.Kind == LispVlaKind.Entity || target.Kind == LispVlaKind.Object)
            {
                DxfItem item = ItemOf(target);
                return item.File.OwnerOf(item);
            }

            return RecordOf(target).OwnerHandle;
        }

        private static long HandleNumber(string handle) =>
            long.TryParse(handle, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out long value) ? value : 0;

        /// <summary>The last subclass marker of the list <c>entget</c> gives (D212): <c>AcDbLine</c>, <c>AcDbAttributeDefinition</c>; of a record <c>AcDbLayerTableRecord</c>.</summary>
        private string ObjectNameOf(LispVlaObject target)
        {
            if (target.Kind != LispVlaKind.Entity && target.Kind != LispVlaKind.Object)
            {
                return ObjectNameOfRecord(RecordOf(target));
            }

            DxfItem item = ItemOf(target);
            string name = target.Kind == LispVlaKind.Object ? "AcDbObject" : "AcDbEntity";

            foreach (KeyValuePair<int, object> pair in LispDrawing.GroupsOf(Document, item))
            {
                if (pair.Key == 100 && pair.Value is string marker)
                {
                    name = marker;
                }
            }

            return name;
        }

        /// <summary><c>Delete</c> erases as <c>entdel</c> does, in the undo step of the evaluation (D223); an entity of a block definition is refused, as <c>entdel</c> cannot take it out.</summary>
        private object Delete(LispVlaObject target)
        {
            DxfItem item = ItemOf(target);
            RefuseLocked(item);

            if (Document.FindEntity(item.Handle) == null)
            {
                throw new LispException(
                    "vla-Delete: deleting an object of a block definition is not supported by OpenCAD2D yet"
                );
            }

            LispDrawing.EntDel(Session, State, new LispEntityName(item.Handle));
            Session.HoldLispStep();
            return null;
        }

        /// <summary>
        /// <c>GetBoundingBox</c> (D216): sets the two symbols to safearrays of three doubles, the lower and upper corners of the
        /// extents of the entity in the WCS, and gives nil.
        /// </summary>
        private object BoundingBox(LispVlaObject target, LispSymbol low, LispSymbol high)
        {
            GeoAabb3 box;

            try
            {
                DxfEntity entity = EntityOf(target);

                using (NeedsFonts(entity) ? Measuring() : null)
                {
                    box = CadSolids.ExtentsOf(CadDefinitionWords.Shown(entity));
                }

                // The frame of a multileader's words as drawn: the library gives none where it cannot measure them.
                if (
                    entity is DxfMLeader mleader
                    && CadCommands.ExplodedMLeader(Document, mleader) is IReadOnlyList<DxfEntity> parts
                )
                {
                    foreach (DxfEntity part in parts)
                    {
                        if (part is DxfPolyline frame)
                        {
                            box = box.Union(frame.GeometricExtents);
                        }
                    }
                }
            }
            catch (InvalidOperationException)
            {
                throw Automation("Invalid extents");
            }

            if (box.IsEmpty)
            {
                throw Automation("Invalid extents");
            }

            if (low != null)
            {
                low.Value = LispSafeArray.Doubles(box.Min.X + 0.0, box.Min.Y + 0.0, box.Min.Z + 0.0);
            }

            if (high != null)
            {
                high.Value = LispSafeArray.Doubles(box.Max.X + 0.0, box.Max.Y + 0.0, box.Max.Z + 0.0);
            }

            return null;
        }

        private static bool NeedsFonts(DxfEntity entity) =>
            entity is DxfDBText
            || entity is DxfMText
            || entity is DxfBlockReference
            || entity is DxfDimension
            || entity is DxfMLeader;

        #endregion

        #region Entity transforms, offset, explode and intersect

        private static GeoTransform3 MatrixFrom(object value, object held, bool legacy)
        {
            var matrix = new double[4, 4];

            if (held is LispSafeArray array)
            {
                if (
                    array.Rank != 2
                    || array.Upper[0] - array.Lower[0] + 1 != 4
                    || array.Upper[1] - array.Lower[1] + 1 != 4
                )
                {
                    throw Automation("Invalid argument");
                }

                for (int r = 0; r < 4; r++)
                {
                    for (int c = 0; c < 4; c++)
                    {
                        matrix[r, c] = FiniteNumber(array.Items[r * 4 + c]);
                    }
                }
            }
            else if (held is LispCons)
            {
                if (!legacy)
                {
                    throw new LispException(
                        "lisp value has no coercion to VARIANT with this type:  " + LispInterpreter.Print(value, true)
                    );
                }

                List<object> rows = ProperListOrMismatch(held);

                if (rows.Count != 4)
                {
                    throw Automation("Invalid argument");
                }

                for (int r = 0; r < 4; r++)
                {
                    List<object> cols = ProperListOrMismatch(rows[r]);

                    if (cols.Count != 4)
                    {
                        throw Automation("Invalid argument");
                    }

                    for (int c = 0; c < 4; c++)
                    {
                        matrix[r, c] = FiniteNumber(cols[c]);
                    }
                }
            }
            else
            {
                throw Mismatch();
            }

            try
            {
                return new GeoTransform3(matrix);
            }
            catch (ArgumentException exception)
            {
                throw Automation(exception.Message);
            }
        }

        private static double FiniteNumber(object raw)
        {
            object item = raw is LispVariant inner ? inner.Value : raw;
            double value =
                item is double real ? real
                : item is int whole ? whole
                : throw Mismatch();

            if (double.IsNaN(value) || double.IsInfinity(value))
            {
                throw Automation("Invalid argument");
            }

            return value;
        }

        private void ApplyPlan(CadEditPlan plan)
        {
            string failure = null;
            Session.OpenLispStep();
            Session.HoldLispStep();
            CadEditResult result = Session.Apply("ACTIVEX", plan.Planned, s =>
            {
                try
                {
                    plan.Write(s);
                }
                catch (Exception exception)
                    when (exception is ArgumentException
                        || exception is InvalidOperationException
                        || exception is NotSupportedException
                    )
                {
                    failure = exception.Message;
                }
            });

            if (failure != null)
            {
                throw Automation(failure);
            }

            if (!result.Succeeded)
            {
                throw Automation(result.Message);
            }
        }

        private object MoveEntity(LispVlaObject target, GeoPoint3 from, GeoPoint3 to)
        {
            var displacement = new GeoVector3(to.X - from.X, to.Y - from.Y, to.Z - from.Z);
            return TransformEntity(
                target,
                GeoTransform3.Translation(displacement),
                "Move",
                CadCommands.Values(displacement.X, displacement.Y)
            );
        }

        private object RotateEntity(LispVlaObject target, GeoPoint3 basePoint, double angle) =>
            TransformEntity(
                target,
                CadEdits.Rotation(new GeoPoint2(basePoint.X, basePoint.Y), angle),
                "Rotate",
                CadCommands.Values(basePoint.X, basePoint.Y, angle)
            );

        private object ScaleEntity(LispVlaObject target, GeoPoint3 basePoint, double factor) =>
            TransformEntity(
                target,
                GeoTransform3.Scaling(basePoint, factor),
                "Scale",
                CadCommands.Values(basePoint.X, basePoint.Y, factor)
            );

        private object TransformEntity(LispVlaObject target, GeoTransform3 transform, string how, string value)
        {
            DxfItem item = ItemOf(target);
            RefuseLocked(item);

            if (Document.FindSpace(item.Handle) != null)
            {
                ApplyPlan(CadEdits.Transform(new[] { item.Handle }, transform, copy: false, how: how, value: value));
                return null;
            }

            ChangeEntity(target, how, e => e.TransformBy(transform));
            return null;
        }

        private DxfBlockTableRecord OwnerBlockOf(LispVlaObject target)
        {
            string ownerHandle = OwnerHandleOf(target);
            return string.IsNullOrEmpty(ownerHandle) ? null : FindRecord(ownerHandle) as DxfBlockTableRecord;
        }

        /// <summary>
        /// The record of entities put into the definition of a block: they draw through the references to it, so only those are
        /// drawn again (<see cref="CadEditRecord.RedrawsUsersOfBlock"/>), and no space is drawn whole.
        /// </summary>
        private static CadEditRecord BlockWritten(string blockName) =>
            new CadEditRecord(CadEditRecordKind.TableChanged, null, "Block", null, blockName)
            {
                RedrawsUsersOfBlock = true,
            };

        private List<LispVlaObject> AppendEntitiesToOwner(LispVlaObject ownerSource, IReadOnlyList<DxfEntity> entities)
        {
            DxfItem item = ItemOf(ownerSource);
            CadSpace space = Document.FindSpace(item.Handle);
            DxfBlockTableRecord block = space != null ? space.Block : OwnerBlockOf(ownerSource);

            if (block == null)
            {
                throw Automation("Invalid owner");
            }

            string blockName = block.Name;
            var addedHandles = new List<string>(entities.Count);
            Session.OpenLispStep();
            Session.HoldLispStep();
            CadEditResult result = Session.Apply(
                "ACTIVEX",
                space == null ? new[] { BlockWritten(blockName) } : null,
                s =>
                {
                    DxfBlockTableRecord liveBlock = s.Database.BlockTable[blockName];
                    CadSpace liveSpace = SpaceOfBlock(s.Document, liveBlock);

                    foreach (DxfEntity piece in entities)
                    {
                        if (liveSpace != null)
                        {
                            s.Append(liveSpace, piece);
                        }
                        else
                        {
                            using (CadDefinitionWords.Measuring(Document, s.Database, new[] { piece }))
                            {
                                liveBlock.AppendEntity(piece);
                            }
                        }

                        addedHandles.Add(piece.Handle);
                    }
                }
            );

            if (!result.Succeeded)
            {
                throw Automation(result.Message);
            }

            var wrapped = new List<LispVlaObject>(addedHandles.Count);

            foreach (string handle in addedHandles)
            {
                wrapped.Add(WrapEntity(LispDrawing.FindItem(Document, handle)));
            }

            return wrapped;
        }

        private LispVlaObject CopyInBlock(
            LispVlaObject target,
            GeoTransform3 transform,
            CadCommands.ReadableMirror kept
        )
        {
            DxfItem item = ItemOf(target);
            DxfBlockTableRecord block = OwnerBlockOf(target);

            if (block == null)
            {
                throw Automation("Invalid owner");
            }

            string handle = item.Handle;
            string blockName = block.Name;
            string addedHandle = null;
            Session.OpenLispStep();
            Session.HoldLispStep();
            CadEditResult result = Session.Apply("ACTIVEX", new[] { BlockWritten(blockName) }, s =>
            {
                DxfBlockTableRecord liveBlock = s.Database.BlockTable[blockName];
                DxfEntity liveSource = DxfEntity.Of(LispDrawing.FindItem(s.Document, handle));
                var redraw = new List<DxfDimension>();
                DxfEntity added = CadCommands.AppendCopy(s, liveSource, null, liveBlock, transform, kept, redraw);
                CadCommands.RedrawDimensions(s.Database, redraw);
                addedHandle = added.Handle;
            });

            if (!result.Succeeded)
            {
                throw Automation(result.Message);
            }

            return WrapEntity(LispDrawing.FindItem(Document, addedHandle));
        }

        private LispVlaObject CopyEntity(LispVlaObject target)
        {
            DxfItem item = ItemOf(target);

            if (Document.FindSpace(item.Handle) != null)
            {
                CadEditPlan plan = CadEdits.Transform(new[] { item.Handle }, GeoTransform3.Identity, copy: true);
                ApplyPlan(plan);
                return WrapEntity(LispDrawing.FindItem(Document, plan.Copies[0]));
            }

            return CopyInBlock(target, GeoTransform3.Identity, null);
        }

        private LispVlaObject MirrorEntity(LispVlaObject target, GeoPoint3 first, GeoPoint3 second)
        {
            DxfItem item = ItemOf(target);
            var a = new GeoPoint2(first.X, first.Y);
            var b = new GeoPoint2(second.X, second.Y);
            GeoTransform3 mirror = CadEdits.MirrorAcross(a, b, Session.Tolerance);

            if (mirror == null)
            {
                throw Automation("Invalid argument");
            }

            if (Document.FindSpace(item.Handle) != null)
            {
                CadEditPlan plan = CadEdits.Mirror(Session, new[] { item.Handle }, a, b, eraseSource: false);
                ApplyPlan(plan);
                return WrapEntity(LispDrawing.FindItem(Document, plan.Copies[0]));
            }

            DxfEntity source = EntityOf(target);
            CadCommands.ReadableMirror kept;

            using (source is DxfDBText || source is DxfBlockReference ? Measuring() : null)
            {
                kept = CadCommands.MirrorReadable(Session, mirror)(source);
            }

            return CopyInBlock(target, kept?.Transform ?? mirror, kept);
        }

        private LispVariant OffsetEntity(LispVlaObject target, double distance)
        {
            if (!(EntityOf(target) is DxfCurve curve))
            {
                throw Automation(CadEdits.CannotOffset);
            }

            IReadOnlyList<DxfCurve> made;

            try
            {
                made = curve.GetOffsetCurves(distance);
            }
            catch (Exception exception)
                when (exception is ArgumentException
                    || exception is InvalidOperationException
                    || exception is NotSupportedException
                )
            {
                throw Automation(CadEdits.CannotOffset);
            }

            if (made == null || made.Count == 0)
            {
                throw Automation(CadEdits.CannotOffset);
            }

            List<DxfCurve> copies = CadCommands.OffsetCopies(made, null);
            var entities = new List<DxfEntity>(copies.Count);

            foreach (DxfCurve copy in copies)
            {
                entities.Add(copy);
            }

            return LispVariant.OfArray(LispSafeArray.Objects(AppendEntitiesToOwner(target, entities)));
        }

        private LispVariant ExplodeEntity(LispVlaObject target)
        {
            DxfEntity source = EntityOf(target);
            IReadOnlyList<DxfEntity> pieces;
            string lost = source is DxfBlockReference reference ? CadCommands.LostByExploding(reference) : null;

            if (lost != null)
            {
                throw Automation(lost + ".");
            }

            try
            {
                pieces = CadDefinitionWords.Explode(Document, source);

                if (source is DxfBlockReference insert)
                {
                    CadTableEditor.ScaleStyledWords(insert, pieces);
                    pieces = CadConstructionGeometry.Exploded(insert, pieces);
                }
            }
            catch (Exception exception)
                when (exception is ArgumentException
                    || exception is InvalidOperationException
                    || exception is NotSupportedException
                )
            {
                throw Automation(exception.Message);
            }

            if (pieces == null || pieces.Count == 0)
            {
                throw Automation("Cannot explode that object.");
            }

            return LispVariant.OfArray(LispSafeArray.Objects(AppendEntitiesToOwner(target, pieces)));
        }

        private LispVariant IntersectEntity(LispVlaObject target, LispVlaObject other, int option)
        {
            if (other.Kind != LispVlaKind.Entity)
            {
                throw Mismatch();
            }

            EnsureLive(other);

            if (option < 0 || option > 3)
            {
                throw Automation("Invalid argument");
            }

            IReadOnlyList<GeoPoint3> points;

            try
            {
                points = EntityOf(target).IntersectWith(EntityOf(other), (DxfIntersect)option);
            }
            catch (Exception exception)
                when (exception is ArgumentException
                    || exception is InvalidOperationException
                    || exception is NotSupportedException
                )
            {
                throw Automation(exception.Message);
            }

            var coords = new double[points.Count * 3];

            for (int i = 0; i < points.Count; i++)
            {
                coords[3 * i] = points[i].X + 0.0;
                coords[3 * i + 1] = points[i].Y + 0.0;
                coords[3 * i + 2] = points[i].Z + 0.0;
            }

            return LispVariant.OfArray(LispSafeArray.Doubles(coords));
        }

        #endregion
    }
}
