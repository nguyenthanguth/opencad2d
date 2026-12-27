using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D.Lisp
{
    // The properties of each kind of object. Names, types and local names are those AutoCAD 2021 dumps.
    internal sealed partial class LispPropertyValues
    {
        private Table TableOf(object value)
        {
            LispEntityName name = value as LispEntityName ?? throw Fail();
            string handle = _ax.State.Resolve(name.Handle, Document);
            DxfItem item = LispDrawing.FindItem(Document, handle);

            if (item == null)
            {
                // AutoCAD 2021 reads the properties of an erased object; a value written to one is refused here.
                DxfEntity gone = (
                    _ax.State.ErasedAs.TryGetValue(handle, out DxfEntity read)
                        ? read
                        : LispDrawing.ErasedEntity(Document, handle)
                ) ?? throw Fail();
                string marker =
                    LispDrawing
                        .GroupsOf(Document, gone.Item)
                        .LastOrDefault(g => g.Key == 100 && g.Value is string)
                        .Value as string;
                Table table = EntityTable(gone, marker ?? "AcDbEntity");
                table.Erased = handle;
                return table;
            }

            DxfDatabase database = Document.Database;
            string record = item.Groups.FirstOrDefault(g => g.TypeCode == 2).Value?.Trim();

            switch (item.Type)
            {
                case "LAYER":
                    return database.LayerTable.Has(record) ? LayerTable(database.LayerTable[record]) : throw Fail();
                case "STYLE":
                    return database.TextStyleTable.Has(record)
                        ? StyleTable(database.TextStyleTable[record])
                        : throw Fail();
                case "LTYPE":
                    return database.LinetypeTable.Has(record)
                        ? LinetypeTable(database.LinetypeTable[record])
                        : throw Fail();
                case "DIMSTYLE":
                    return database.DimStyleTable.Has(record)
                        ? DimStyleTable(database.DimStyleTable[record])
                        : throw Fail();
            }

            if (_ax.Wrap(handle)?.Kind != LispVlaKind.Entity)
            {
                throw Fail();
            }

            return EntityTable(DxfEntity.Of(item) ?? throw Fail());
        }

        #region Entities

        private void Change<T>(DxfEntity entity, string label, Action<T> change, bool places = false)
            where T : DxfEntity => _ax.ChangeEntity(_ax.WrapEntity(entity.Item), label, e =>
            {
                // At an annotation scale other than the object's default the change is of what that scale shows.
                DxfDBText words = e is DxfDBText held && !held.IsDefaultAlignment ? held : null;
                string before = words == null ? null : CadCommands.StartKey(words);
                bool placed = CadCommands.AtShownScale(Document, e, () =>
                {
                    CadCommands.GiveShown(Document, e);
                    OnRecordAlone(e, () => change((T)e));
                });

                // On the record alone, as the change: a setter that sees the contexts takes the place its default one has been
                // given for the record's, and leaves the record.
                if (places && !placed && e is DxfDBText text)
                {
                    OnRecordAlone(e, () => LispDrawing.AlignText(Document, text));
                }
                else if (!placed && words != null)
                {
                    OnRecordAlone(e, () => CadCommands.RealignUnmeasured(Document, words, before));
                }
            });

        // A setter of the library writes an annotative object into the context of the scale 1:1, or the default, whatever the
        // current scale is. The change is made with the contexts out of its sight, on the record alone, as entmod writes it;
        // what the current scale keeps of it is written by AtShownScale. A dimension is changed as C8's rule changes it.
        private void OnRecordAlone(DxfEntity e, Action change)
        {
            DxfFile file = Document.Database.File;
            string contexts =
                e is DxfDimension || !IsAnnotative(e) || !file.HoldsObjects ? null : file.ExtensionDictionaryOf(e.Item);

            if (contexts == null)
            {
                change();
                return;
            }

            file.SetExtensionDictionary(e.Item, null);

            try
            {
                change();
            }
            finally
            {
                file.SetExtensionDictionary(e.Item, contexts);
            }
        }

        private Table EntityTable(DxfEntity entity, string className = null)
        {
            var table = new Table { ClassName = className ?? _ax.ObjectNameOf(_ax.WrapEntity(entity.Item)) };
            General(table, entity);

            switch (entity)
            {
                case DxfLine line:
                    Line(table, line);
                    break;
                case DxfCircle circle:
                    Circle(table, circle);
                    break;
                case DxfArc arc:
                    Arc(table, arc);
                    break;
                case DxfEllipse ellipse:
                    Ellipse(table, ellipse);
                    break;
                case DxfHelix helix:
                    Helix(table, helix);
                    break;
                case DxfSpline spline:
                    Spline(table, spline);
                    break;
                case DxfDBPoint point:
                    Point(table, point);
                    break;
                case DxfPolyline polyline when entity.Item.Type == "LWPOLYLINE":
                    Polyline(table, polyline);
                    break;
                case DxfAttributeDefinition definition:
                    Words(table, definition);
                    Definition(table, definition);
                    break;
                case DxfAttributeReference attribute:
                    Words(table, attribute);
                    Attribute(table, attribute);
                    break;
                case DxfDBText text:
                    Words(table, text);
                    break;
                case DxfMText paragraph:
                    Paragraph(table, paragraph);
                    break;
                case DxfBlockReference insert when entity.Item.Type == "INSERT":
                    Insert(table, insert);
                    break;
                case DxfDimension dimension:
                    Dimension(table, dimension);
                    break;
                case DxfHatch hatch:
                    Hatch(table, hatch);
                    break;
                case DxfTolerance tolerance:
                    DimensionStyle<DxfTolerance>(
                        table,
                        tolerance,
                        () => tolerance.DimensionStyleName,
                        (x, name) => x.DimensionStyleName = name
                    );
                    break;
                case DxfLeader leader:
                    Leader(table, leader);
                    break;
                case DxfMLeader mleader:
                    MultiLeader(table, mleader);
                    break;
                case DxfTable grid:
                    Grid(table, grid);
                    Breaks(table, grid);
                    break;
                case DxfFace face:
                    Face(table, face);
                    break;
                case DxfViewport viewport:
                    Viewport(table, viewport);
                    break;
                case DxfUnknownEntity solid when solid.DxfName == "3DSOLID":
                    Solid(table, solid);
                    break;
                case DxfUnknownEntity region when region.DxfName == "REGION":
                    Region(table, region);
                    break;
            }

            return table;
        }

        // A region's own, named as AutoCAD 2021 dumps AcDbRegion: none of them is written, and there is no Centroid.
        private void Region(Table t, DxfUnknownEntity e)
        {
            DxfRegionShape Shape() => e.GetRegionShape() ?? throw Fail();

            t.Real("Area", "Area", () => Shape().Area);
            t.Vector("Normal", "Normal", () => Shape().Normal);
            t.Real("Perimeter", "Perimeter", () => Shape().Perimeter);
            t.Real("TrimmedArea", null, () => 0.0);
        }

        // The four edges of a 3DFACE, 1 visible.
        private void Face(Table t, DxfFace e)
        {
            for (int i = 0; i < 4; i++)
            {
                short edge = (short)i;
                string label = "Edge " + (i + 1).ToString(CultureInfo.InvariantCulture);
                t.Flag(
                    "VisibilityEdge" + (i + 1).ToString(CultureInfo.InvariantCulture),
                    label,
                    () => e.IsEdgeVisibleAt(edge),
                    v => Palette(e, label, v ? "Visible" : "Hidden")
                );
            }
        }

        private void General(Table t, DxfEntity e)
        {
            DxfDatabase database = Document.Database;
            string handle = e.Item.Handle;

            t.Text("ClassName", "AcString", null, () => string.Empty);
            t.Add(
                "Color",
                "AcCmColor",
                "Color",
                () => ColorValue(e.Color),
                v =>
                {
                    DxfColor color = ColorFrom(v);
                    Change<DxfEntity>(e, "Color", x =>
                    {
                        x.Color = color;

                        if (color.IsByLayer)
                        {
                            x.Item.Colour = null;
                        }
                    });
                }
            ).Shown = () => ColorShown(e.Color);

            // AutoCAD 2021 answers nil for the handle, and dumps it.
            t.Add("Handle", "AcDbHandle", null, () => null).Shown = () => handle.ToLowerInvariant();
            t.Id(
                "LayerId",
                "Layer",
                () => database.LayerTable.Has(e.Layer) ? database.LayerTable[e.Layer].Handle : null,
                v =>
                {
                    string layer = database.LayerTable.FirstOrDefault(r => Same(r.Handle, v))?.Name ?? throw Fail();
                    Change<DxfEntity>(e, "Layer", x => x.Layer = layer);
                }
            );
            t.Add(
                "LineWeight",
                "AcDb::LineWeight",
                "Lineweight",
                () => (int)e.LineWeight,
                v =>
                {
                    DxfLineWeight weight = WeightFrom(v);
                    Change<DxfEntity>(e, "Lineweight", x =>
                    {
                        x.LineWeight = weight;

                        // As the color: by layer is no group 370.
                        if (weight == DxfLineWeight.ByLayer)
                        {
                            x.Item.File.SetCommon(x.Item, 370, null);
                        }
                    });
                }
            );
            t.Id(
                "LinetypeId",
                "Linetype",
                () => database.LinetypeTable.Has(e.Linetype) ? database.LinetypeTable[e.Linetype].Handle : null,
                v =>
                {
                    string linetype = database.LinetypeTable.FirstOrDefault(r => Same(r.Handle, v))?.Name
                        ?? throw Fail();
                    Change<DxfEntity>(e, "Linetype", x => x.Linetype = linetype);
                }
            );
            t.Real(
                "LinetypeScale",
                "Linetype scale",
                () => e.LinetypeScale,
                v =>
                {
                    double scale = v >= 0.0 ? v : throw Fail();
                    Change<DxfEntity>(e, "Linetype scale", x =>
                    {
                        // AutoCAD 2021 takes nought, which the library's setter refuses.
                        if (scale > 0.0)
                        {
                            x.LinetypeScale = scale;
                        }
                        else
                        {
                            x.Item.File.SetCommon(x.Item, 48, "0.0");
                        }
                    });
                }
            );
            t.Text("LocalizedName", "AcString", null, () => LocalizedName(e));
            t.Id("ObjectId", null, () => handle);
            t.Id("OwnerId", null, () => e.Item.File.OwnerOf(e.Item));
            t.Text("PlotStyleName", "AcString", "Plot style", () => "ByColor");
            t.Add(
                "Transparency",
                "AcCmTransparency",
                "Transparency",
                () => PercentOf(e.Transparency),
                v =>
                {
                    // Out of range, AutoCAD 2021 makes the object fully transparent: 100.
                    int percent = Whole(v) is int given && given >= -2 && given <= 90 ? given : 100;
                    DxfTransparency transparency = CadPropertyEditor.TransparencyFromCode(percent);
                    Change<DxfEntity>(e, "Transparency", x => x.Transparency = transparency);
                }
            ).Shown = () => TransparencyShown(e.Transparency);

            // AcDb::Visibility: 0 is visible.
            t.Add(
                "Visible",
                "AcDb::Visibility",
                null,
                () => e.Visible ? 0 : 1,
                v =>
                {
                    bool visible = Within(Whole(v), 0, 1) == 0;
                    Change<DxfEntity>(e, "Visible", x => x.Visible = visible);
                }
            );
        }

        private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        private static string LocalizedName(DxfEntity entity)
        {
            switch (entity)
            {
                case DxfRotatedDimension _:
                    return "Rotated Dimension";
                case DxfRadialDimension _:
                    return "Radial Dimension";
                case DxfDiametricDimension _:
                    return "Diametric Dimension";
                case DxfOrdinateDimension _:
                    return "Ordinate Dimension";
                case DxfLineAngularDimension2 _:
                    return "Angular Dimension";
                case DxfPoint3AngularDimension _:
                    return "3 Point Angular Dimension";
                case DxfArcDimension _:
                    return "Arc";
                case DxfTable _:
                    return "Table";
                case DxfAlignedDimension _:
                    return "Aligned Dimension";
                case DxfAttributeDefinition _:
                    return "Attribute Definition";
                case DxfAttributeReference _:
                    return "Attribute";
                case DxfBlockReference _:
                    return "Block Reference";
                case DxfPolyline _:
                    return "Polyline";
                case DxfDBText _:
                    return "Text";
                case DxfMText _:
                    return "MText";
                case DxfMLeader _:
                    return "Multileader";
                case DxfDBPoint _:
                    return "Point";
                default:
                    string type = entity.Item.Type;
                    return type.Substring(0, 1) + type.Substring(1).ToLowerInvariant();
            }
        }

        // Thickness, and the normal of the plane, of the kinds that have them. AutoCAD 2021 sets the normal of a line, a point,
        // a polyline, words, a block reference and a hatch, and refuses that of a circle, an arc and an ellipse.
        private void Plane<T>(
            Table t,
            T e,
            Func<GeoVector3> normal,
            Func<double> thickness,
            Action<T, double> set,
            Action<T, GeoVector3> turn = null
        )
            where T : DxfEntity
        {
            if (turn == null)
            {
                t.Vector("Normal", null, normal);
            }
            else
            {
                t.Point(
                    "Normal",
                    null,
                    () =>
                    {
                        GeoVector3 n = normal();
                        return new GeoPoint3(n.X, n.Y, n.Z);
                    },
                    p =>
                    {
                        var given = new GeoVector3(p.X, p.Y, p.Z);
                        double length = given.Length;

                        if (!(length > 0.0))
                        {
                            throw Fail();
                        }

                        Change<T>(e, "Normal", x => turn(x, given * (1.0 / length)));
                    }
                );
            }

            if (thickness != null)
            {
                t.Real("Thickness", "Thickness", thickness, v => Change<T>(e, "Thickness", x => set(x, v)));
            }
        }

        private void Line(Table t, DxfLine e)
        {
            t.Real("Angle", "Angle", () => e.Angle);
            t.Vector("Delta", "Delta", () => e.EndPoint - e.StartPoint);
            t.Point("StartPoint", "Start", () => e.StartPoint, p => Change<DxfLine>(e, "Start", x => x.StartPoint = p));
            t.Point("EndPoint", "End", () => e.EndPoint, p => Change<DxfLine>(e, "End", x => x.EndPoint = p));
            t.Real("Length", "Length", () => e.Length);
            t.Real("StartParam", null, () => e.StartParam);
            t.Real("EndParam", null, () => e.EndParam);
            Plane(t, e, () => e.Normal, () => e.Thickness, (x, v) => x.Thickness = v, (x, n) => x.Normal = n);
        }

        private void Circle(Table t, DxfCircle e)
        {
            void Radius(double radius)
            {
                Positive(radius);
                Change<DxfCircle>(e, "Radius", x => x.Radius = radius);
            }

            t.Point("Center", "Center", () => e.Center, p => Change<DxfCircle>(e, "Center", x => x.Center = p));
            t.Real("Radius", "Radius", () => e.Radius, Radius);
            t.Real("Diameter", "Diameter", () => e.Diameter, v => Radius(v / 2.0));
            t.Real("Circumference", "Circumference", () => e.Circumference, v => Radius(v / (2.0 * Math.PI)));
            t.Real("Area", "Area", () => e.Area);
            t.Real("StartParam", null, () => e.StartParam);
            t.Real("EndParam", null, () => e.EndParam);
            Plane(t, e, () => e.Normal, () => e.Thickness, (x, v) => x.Thickness = v);
        }

        private void Arc(Table t, DxfArc e)
        {
            t.Point("Center", "Center", () => e.Center, p => Change<DxfArc>(e, "Center", x => x.Center = p));
            t.Real(
                "Radius",
                "Radius",
                () => e.Radius,
                v =>
                {
                    Positive(v);
                    Change<DxfArc>(e, "Radius", x => x.Radius = v);
                }
            );
            t.Real(
                "StartAngle",
                "Start angle",
                () => e.StartAngle,
                v => Change<DxfArc>(e, "Start angle", x => x.StartAngle = v)
            );
            t.Real("EndAngle", "End angle", () => e.EndAngle, v => Change<DxfArc>(e, "End angle", x => x.EndAngle = v));
            t.Real("TotalAngle", "Total angle", () => e.TotalAngle);
            t.Real("Length", "Arc length", () => e.Length);
            t.Real("Area", "Area", () => e.Area);
            t.Point("StartPoint", "Start", () => e.StartPoint);
            t.Point("EndPoint", "End", () => e.EndPoint);
            t.Real("StartParam", null, () => e.StartParam);
            t.Real("EndParam", null, () => e.EndParam);
            Plane(t, e, () => e.Normal, () => e.Thickness, (x, v) => x.Thickness = v);
        }

        private void Ellipse(Table t, DxfEllipse e)
        {
            GeoPoint3 Open(bool start) =>
                e.Closed ? throw Fail()
                : start ? e.StartPoint
                : e.EndPoint;

            t.Point("Center", "Center", () => e.Center, p => Change<DxfEllipse>(e, "Center", x => x.Center = p));
            t.Vector("MajorAxis", "Major axis vector", () => e.MajorAxis);
            t.Vector("MinorAxis", "Minor axis vector", () => e.MinorAxis);
            t.Real(
                "MajorRadius",
                "Major radius",
                () => e.MajorAxis.Length,
                v =>
                {
                    // The minor radius stays, and the major one may not be the shorter.
                    double minor = e.MinorAxis.Length;

                    if (!(v >= minor) || !(v > 0.0))
                    {
                        throw Fail();
                    }

                    GeoVector3 axis = e.MajorAxis * (v / e.MajorAxis.Length);
                    double start = e.StartAngle;
                    double end = e.EndAngle;
                    Change<DxfEllipse>(e, "Major radius", x => x.Set(x.Center, x.Normal, axis, minor / v, start, end));
                }
            );
            t.Real(
                "MinorRadius",
                "Minor radius",
                () => e.MinorAxis.Length,
                v =>
                {
                    double ratio = v / e.MajorAxis.Length;

                    if (!(ratio > 0.0) || ratio > 1.0)
                    {
                        throw Fail();
                    }

                    Change<DxfEllipse>(e, "Minor radius", x => x.RadiusRatio = ratio);
                }
            );
            t.Real(
                "RadiusRatio",
                "Radius ratio",
                () => e.RadiusRatio,
                v =>
                {
                    if (!(v > 0.0) || v > 1.0)
                    {
                        throw Fail();
                    }

                    Change<DxfEllipse>(e, "Radius ratio", x => x.RadiusRatio = v);
                }
            );
            t.Real(
                "StartAngle",
                "Start angle",
                () => e.StartAngle,
                v => Change<DxfEllipse>(e, "Start angle", x => x.StartAngle = v)
            );
            t.Real(
                "EndAngle",
                "End angle",
                () => e.EndAngle,
                v => Change<DxfEllipse>(e, "End angle", x => x.EndAngle = v)
            );
            t.Real(
                "StartParam",
                null,
                () => e.StartParam,
                v => Change<DxfEllipse>(e, "Start angle", x => x.StartParam = v)
            );
            t.Real("EndParam", null, () => e.EndParam, v => Change<DxfEllipse>(e, "End angle", x => x.EndParam = v));
            t.Point("StartPoint", "Start", () => Open(true));
            t.Point("EndPoint", "End", () => Open(false));
            t.Real("Area", "Area", () => LispDrawing.AreaOf(e) ?? throw Fail());
            Plane(t, e, () => e.Normal, null, null);
        }

        // A helix, its properties named as AutoCAD 2021 dumps AcDbHelix; a value the helix refuses fails.
        private void Helix(Table t, DxfHelix e)
        {
            void Set(string label, Func<DxfHelix, bool> edit)
            {
                if (!edit((DxfHelix)e.Clone()))
                {
                    throw Fail();
                }

                Change<DxfHelix>(e, label, x => edit(x));
            }

            void Value(string label, double v, Action<DxfHelix, double> set) =>
                Set(label, h => CadHelix.TrySet(h, x => set(x, v)));

            t.Point(
                "AxisVector",
                null,
                () => new GeoPoint3(e.AxisVector.X, e.AxisVector.Y, e.AxisVector.Z),
                p => Set("AxisVector", h => CadHelix.TrySetAxis(h, new GeoVector3(p.X, p.Y, p.Z)))
            );
            t.Real(
                "BaseRadius",
                "Base Radius",
                () => e.BaseRadius,
                v => Value("Base Radius", v, (x, n) => x.BaseRadius = n)
            );
            t.Add(
                "Constrain",
                "AcDbHelix::ConstrainType",
                "Constrain",
                () => (int)e.Constrain,
                v =>
                {
                    int kind = Within(Whole(v), 0, 2);
                    Change<DxfHelix>(e, "Constrain", x => x.Constrain = (DxfHelixConstraint)kind);
                }
            );
            t.Real("Height", "Height", () => e.Height, v => Set("Height", h => CadHelix.TrySetHeight(h, v)));
            t.Point(
                "Position",
                "Position",
                () => e.AxisBasePoint,
                p => Set("Position", h => CadHelix.TrySet(h, x => x.AxisBasePoint = p))
            );
            t.Point("StartPoint", "Start", () => e.StartPoint);
            t.Point("EndPoint", "End", () => e.EndPoint);
            t.Real("StartParam", null, () => e.StartParam);
            t.Real("EndParam", null, () => e.EndParam);
            t.Real(
                "TopRadius",
                "Top Radius",
                () => e.TopRadius,
                v => Value("Top Radius", v, (x, n) => x.TopRadius = n)
            );
            t.Real("TotalLength", "Total length", () => e.GetDistanceAtParameter(e.EndParam));
            t.Real(
                "TurnHeight",
                "Turn Height",
                () => e.TurnHeight,
                v => Value("Turn Height", v, (x, n) => x.TurnHeight = n)
            );
            t.Real("TurnSlope", "Turn Slope", () => Math.Atan2(e.TopRadius - e.BaseRadius, e.Height));
            t.Real("Turns", "Turns", () => e.Turns, v => Set("Turns", h => CadHelix.TrySetTurns(h, v)));
            t.Flag(
                "Twist",
                "Counterclockwise",
                () => e.CounterClockwise,
                on => Change<DxfHelix>(e, "Counterclockwise", x => x.CounterClockwise = on)
            );
        }

        private void Spline(Table t, DxfSpline e)
        {
            t.Flag("Closed", "Closed", () => e.Closed);
            t.Add("Degree", "int", "Degree", () => e.Degree);
            t.Flag("HasFitData", null, () => e.HasFitData);
            t.Add("NumFitPoints", "int", "Number of fit points", () => e.HasFitData ? e.NumFitPoints : throw Fail());
            t.Real("FitTolerance", "Fit tolerance", () => e.HasFitData ? e.FitTolerance : throw Fail());
            t.Point("StartPoint", "Start", () => e.StartPoint);
            t.Point("EndPoint", "End", () => e.EndPoint);
            t.Real("StartParam", null, () => e.StartParam);
            t.Real("EndParam", null, () => e.EndParam);

            // An open spline encloses nothing here (AutoCAD 2021), whatever the AREA command measures of one.
            t.Real("Area", "Area", () => (e.Closed ? LispDrawing.AreaOf(e) : null) ?? throw Fail());
        }

        private void Point(Table t, DxfDBPoint e)
        {
            t.Point(
                "Position",
                "Position",
                () => e.Position,
                p => Change<DxfDBPoint>(e, "Position", x => x.Position = p)
            );
            t.Real(
                "EcsRotation",
                null,
                () => e.EcsRotation,
                v => Change<DxfDBPoint>(e, "Rotation", x => x.EcsRotation = v)
            );
            Plane(t, e, () => e.Normal, () => e.Thickness, (x, v) => x.Thickness = v, (x, n) => x.Normal = n);
        }

        private void Polyline(Table t, DxfPolyline e)
        {
            t.Flag("Closed", "Closed", () => e.Closed, v => Change<DxfPolyline>(e, "Closed", x => x.Closed = v));
            t.Flag(
                "Plinegen",
                "Linetype generation",
                () => e.Plinegen,
                v => Change<DxfPolyline>(e, "Linetype generation", x => x.Plinegen = v)
            );
            t.Real(
                "ConstantWidth",
                "Global width",
                () => OneWidth(e),
                v =>
                {
                    double width = v >= 0.0 ? v : throw Fail();
                    Change<DxfPolyline>(e, "Global width", x => x.ConstantWidth = width);
                }
            );
            t.Real(
                "Elevation",
                "Elevation",
                () => e.Elevation,
                v => Change<DxfPolyline>(e, "Elevation", x => x.Elevation = v)
            );
            t.Flag("HasBulges", null, () => e.HasBulges);
            t.Flag("HasWidth", null, () => e.HasWidth);
            t.Real("Length", "Length", () => e.Length);
            t.Real("Area", "Area", () => LispDrawing.AreaOf(e) ?? throw Fail());
            t.Real("StartParam", null, () => e.StartParam);
            t.Real("EndParam", null, () => e.EndParam);
            Plane(t, e, () => e.Normal, () => e.Thickness, (x, v) => x.Thickness = v, (x, n) => x.Normal = n);
            t.Add("Vertices", "AcDbPolylineVertex", null, null).Items = Vertices(e);
        }

        // The start (40) or end (41) width of a vertex. AutoCAD 2021 keeps a negative one as it is given, which the library's
        // setters refuse: it is set to the size of the number first, and the sign written into the vertex's group.
        private static void SetWidth(DxfPolyline e, int vertex, int code, double width)
        {
            double size = Math.Abs(width);
            Action<int, double> set = code == 40 ? (Action<int, double>)e.SetStartWidthAt : e.SetEndWidthAt;

            // A width the vertex has already, its global width's among them, would be left unwritten: another is given first, so
            // that the vertex has a group of its own for the sign.
            if (width < 0.0)
            {
                set(vertex, size + 1.0);
            }

            set(vertex, size);

            if (width >= 0.0)
            {
                return;
            }

            DxfFile file = e.Item.File;
            var groups = file.TailOf(e.Item, 0)
                .Select(g => new KeyValuePair<int, string>(g.TypeCode, g.Value))
                .ToList();
            int at = -1;

            for (int i = 0, seen = -1; i < groups.Count && at < 0; i++)
            {
                if (groups[i].Key == 10 && ++seen == vertex)
                {
                    at = i;
                }
            }

            int place = at + 1;

            while (place < groups.Count && groups[place].Key != 10 && groups[place].Key != code)
            {
                place++;
            }

            var written = new KeyValuePair<int, string>(code, width.ToString("R", CultureInfo.InvariantCulture));

            if (at >= 0 && place < groups.Count && groups[place].Key == code)
            {
                groups[place] = written;
                file.ReplaceTail(e.Item, 0, groups);
            }
        }

        // A polyline whose segments are of several widths has no global one (AutoCAD 2021).
        private static double OneWidth(DxfPolyline e)
        {
            double width = e.ConstantWidth;

            for (int i = 0; i < e.NumberOfVertices; i++)
            {
                double start = e.GetStartWidthAt(i);
                double end = e.GetEndWidthAt(i);

                // The last vertex of an open polyline starts no segment.
                if ((i < e.NumberOfVertices - 1 || e.Closed) && (start != end || start != e.GetStartWidthAt(0)))
                {
                    throw Fail();
                }
            }

            return width;
        }

        // (getpropertyvalue pl "Vertices" 1 "Bulge"): the collection, the vertex from 0, the member.
        private Collection Vertices(DxfPolyline e)
        {
            int Index(object[] a) => Within(Whole(a[2]), 0, e.NumberOfVertices - 1);

            Table Vertex(int i)
            {
                var t = new Table();
                t.Real(
                    "Bulge",
                    null,
                    () => e.GetBulgeAt(i),
                    v => Change<DxfPolyline>(e, "Bulge", x => x.SetBulgeAt(i, v))
                );
                t.Real(
                    "StartWidth",
                    "Start segment width",
                    () => e.GetStartWidthAt(i),
                    v => Change<DxfPolyline>(e, "Start segment width", x => SetWidth(x, i, 40, v))
                );
                t.Real(
                    "EndWidth",
                    "End segment width",
                    () => e.GetEndWidthAt(i),
                    v => Change<DxfPolyline>(e, "End segment width", x => SetWidth(x, i, 41, v))
                );
                t.Point(
                    "Position",
                    "Vertex",
                    () =>
                    {
                        // A point of the polyline's plane, with no third number (AutoCAD 2021, elevation 3: (10 0 0)).
                        GeoPoint2 at = e.GetPoint2dAt(i);
                        return new GeoPoint3(at.X, at.Y, 0.0);
                    },
                    p => Change<DxfPolyline>(e, "Vertex", x => x.SetPointAt(i, new GeoPoint2(p.X, p.Y)))
                );
                return t;
            }

            Property Member(object[] a) => Vertex(Index(a)).Find(a[3]);

            return new Collection
            {
                Get = a => a.Length == 4 ? Member(a).Get() : throw Fail(),
                Set = a => (a.Length >= 5 ? Member(a).Set ?? throw Fail() : throw Fail())(a[4]),
                // AutoCAD 2021 lists each item's members and gets none of them.
                Dump = text =>
                {
                    for (int i = 0; i < e.NumberOfVertices; i++)
                    {
                        text.Append("Item ").Append(i).Append(":\n");

                        foreach (Property p in Vertex(i).Properties)
                        {
                            if (p.Type != null && !p.Name.EndsWith("/Z", StringComparison.Ordinal))
                            {
                                text.Append("    ").Append(p.Name).Append(" (type: ").Append(p.Type).Append(')');

                                if (p.Local != null)
                                {
                                    text.Append("  (LocalName: ").Append(p.Local).Append(')');
                                }

                                text.Append(" = Failed to get value\n");
                            }
                        }
                    }
                },
            };
        }

        #endregion

        #region Words

        // What the current annotation scale shows of an annotative object, where the record holds another scale's.
        private IReadOnlyDictionary<int, double> ShownNumbers(DxfEntity e)
        {
            IReadOnlyList<DxfTypedValue> own = e.Item.Groups;
            IReadOnlyList<DxfTypedValue> groups = CadCommands.ShownGroups(Document, e, own);

            if (ReferenceEquals(groups, own))
            {
                return null;
            }

            var numbers = new Dictionary<int, double>();

            foreach (DxfTypedValue group in groups)
            {
                if (
                    group.TypeCode >= 10
                    && group.TypeCode <= 59
                    && !numbers.ContainsKey(group.TypeCode)
                    && double.TryParse(group.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double n)
                )
                {
                    numbers.Add(group.TypeCode, n);
                }
            }

            return numbers;
        }

        // A point the current scale shows, where a list holds it: in the world, or in the plane of the normal given.
        private GeoPoint3 ShownPoint(DxfEntity e, int code, GeoPoint3 kept, GeoVector3? plane = null)
        {
            IReadOnlyDictionary<int, double> n = ShownNumbers(e);

            if (n == null || !n.ContainsKey(code))
            {
                return kept;
            }

            var listed = new GeoPoint3(
                n[code],
                n.TryGetValue(code + 10, out double y) ? y : 0.0,
                n.TryGetValue(code + 20, out double z) ? z : 0.0
            );
            return plane is GeoVector3 normal ? DxfEntity.OcsToWorld(normal, listed) : listed;
        }

        // Group 53 of a dimension's list, its words' turn, is in degrees too.
        private double ShownTurn(DxfDimension e)
        {
            IReadOnlyDictionary<int, double> n = ShownNumbers(e);
            return n == null ? e.TextRotation
                : n.TryGetValue(53, out double degrees) ? degrees * Math.PI / 180.0
                : 0.0;
        }

        // Group 50 of the list is in degrees.
        private double ShownRotation(DxfEntity e, double kept)
        {
            IReadOnlyDictionary<int, double> n = ShownNumbers(e);
            return n != null && n.TryGetValue(50, out double degrees) ? degrees * Math.PI / 180.0 : kept;
        }

        private static bool IsAnnotative(DxfEntity e) => e.Annotative == DxfAnnotativeStates.True;

        // Annotative, set and taken off as the Properties palette does it.
        private void Annotative(Table t, DxfEntity e) =>
            t.Flag(
                "Annotative",
                "Annotative",
                () => IsAnnotative(e),
                on => Palette(e, "Annotative", on ? "Yes" : "No")
            );

        private void Palette(DxfEntity e, string label, string value)
        {
            _session.OpenLispStep();

            if (!CadPropertyEditor.Set(Document, new[] { e.Item.Handle }, label, value).Succeeded)
            {
                throw Fail();
            }
        }

        // The paper and model heights an annotative text shows at the current scale; a text of none has neither.
        private void TextHeights(Table t, DxfEntity e, Action<double> setModel)
        {
            double Height(bool paper) =>
                CadProperties.TryAnnotativeTextHeights(
                    Document.Database,
                    e,
                    out double paperHeight,
                    out double modelHeight,
                    out _,
                    out _
                )
                    ? paper
                        ? paperHeight
                        : modelHeight
                    : throw Fail();

            t.Real(
                "PaperTextHeight",
                "Paper text height",
                () => Height(true),
                v =>
                {
                    Positive(v);

                    // A text of no annotation scale takes it and does nothing, as AutoCAD 2021 does.
                    if (!IsAnnotative(e))
                    {
                        return;
                    }

                    _session.OpenLispStep();
                    CadEditResult result = CadPropertyEditor.Set(
                        Document,
                        new[] { e.Item.Handle },
                        "Paper text height",
                        v.ToString("R", CultureInfo.InvariantCulture)
                    );

                    if (!result.Succeeded)
                    {
                        throw Fail();
                    }
                }
            );
            // AutoCAD 2021 sets a TEXT's and no MTEXT's.
            t.Real(
                "ModelTextHeight",
                "Model text height",
                () => Height(false),
                setModel == null
                    ? (Action<double>)null
                    : v =>
                    {
                        Positive(v);

                        if (IsAnnotative(e))
                        {
                            setModel(v);
                        }
                    }
            );
        }

        private void SetWords<T>(T e, string words)
            where T : DxfEntity => Change<T>(e, "Contents", x =>
            {
                using (new LispActiveX.MeasuringScope(Document))
                {
                    CadFields.Set(x, words, CadCommands.FieldContext(_session, CadFieldContexts.Demand));
                }
            });

        private string StyleName(string handle) =>
            Document.Database.TextStyleTable.FirstOrDefault(r => Same(r.Handle, handle))?.Name ?? throw Fail();

        private string StyleHandle(string name) =>
            Document.Database.TextStyleTable.Has(name) ? Document.Database.TextStyleTable[name].Handle : null;

        // TEXT, ATTDEF and ATTRIB. The justification numbers are AcTextAlignment: 0 left ... 5 fit, then 6 to 8 top,
        // 9 to 11 middle and 12 to 14 bottom.
        private void Words(Table t, DxfDBText e)
        {
            bool attribute = e.Item.Type != "TEXT";
            // The mode across is each annotation scale's own; up and down is every scale's.
            int horizontal = CadCommands
                .ShownGroups(Document, e, e.Item.Groups)
                .Where(g => g.TypeCode == 72)
                .Select(g => int.Parse(g.Value.Trim(), CultureInfo.InvariantCulture))
                .DefaultIfEmpty(0)
                .First();
            int vertical = (int)e.VerticalMode;
            int justify = vertical == 0 ? horizontal : 6 + ((3 - vertical) * 3) + horizontal;

            void Justify(int alignment)
            {
                Within(alignment, 0, 14);

                // An annotative text is never Aligned or Fit.
                if ((alignment == 3 || alignment == 5) && IsAnnotative(e))
                {
                    throw Fail();
                }

                Change<DxfDBText>(e, "Justify", x =>
                {
                    using (new LispActiveX.MeasuringScope(Document))
                    {
                        Justified(x, alignment);
                    }
                });
            }

            void Modes(int across, int up)
            {
                Within(across, 0, 5);
                Within(up, 0, 3);

                if (up != 0 && across > 2)
                {
                    throw Fail();
                }

                // Across alone on the baseline; else the rows from the top down: vertical modes 3, 2, 1.
                Justify(up == 0 ? across : 6 + ((3 - up) * 3) + across);
            }

            // A position of an ATTDEF or an ATTRIB is not given by AutoCAD 2021, nor the second point of an ATTRIB.
            if (!attribute)
            {
                t.Point(
                    "Position",
                    "Position",
                    () => ShownPoint(e, 10, e.Position, e.Normal),
                    justify == 0 || justify == 3 || justify == 5
                        ? p => Change<DxfDBText>(e, "Position", x => x.Position = p, places: true)
                        : (Action<GeoPoint3>)null
                );
            }

            if (e.Item.Type != "ATTRIB")
            {
                t.Point(
                    "AlignmentPoint",
                    "Text alignment",
                    () => ShownPoint(e, 11, e.AlignmentPoint, e.Normal),
                    justify != 0
                        ? p =>
                            Change<DxfDBText>(
                                e,
                                "Alignment point",
                                x =>
                                {
                                    // The first point goes to the plane of the second: a text has one elevation.
                                    x.Position += x.Normal * (p - x.Position).DotProduct(x.Normal);
                                    x.AlignmentPoint = p;
                                },
                                places: true
                            )
                        : (Action<GeoPoint3>)null
                );
            }

            t.Real(
                "Height",
                "Height",
                () => IsAnnotative(e) ? throw Fail() : e.Height,
                v =>
                {
                    Positive(v);
                    Change<DxfDBText>(e, "Height", x => x.Height = v, places: true);
                }
            );
            TextHeights(t, e, v => Change<DxfDBText>(e, "Height", x => x.Height = v, places: true));
            t.Add("HorizontalMode", "AcDb::TextHorzMode", null, () => horizontal, v => Modes(Whole(v), vertical));
            t.Add(
                "VerticalMode",
                "AcDb::TextVertMode",
                null,
                () => (int)e.VerticalMode,
                v => Modes(horizontal, Whole(v))
            );
            t.Add("Justify", "AcDbText::AcTextAlignment", "Justify", () => justify, v => Justify(Whole(v)));
            // Read only on aligned and fitted words, whose two points say the angle, as AutoCAD 2021 has it.
            t.Real(
                "Rotation",
                "Rotation",
                () => ShownRotation(e, e.Rotation),
                e.HorizontalMode == DxfTextHorizontalMode.TextAlign || e.HorizontalMode == DxfTextHorizontalMode.TextFit
                    ? (Action<double>)null
                    : v => Change<DxfDBText>(e, "Rotation", x => x.Rotation = CadUnits.NormalizeAngle(v), places: true)
            );
            t.Text("TextString", "AcString", attribute ? null : "Contents", () => e.TextString, v => SetWords(e, v));
            t.Id(
                "TextStyleId",
                "Style",
                () => StyleHandle(e.TextStyleName),
                v =>
                {
                    string style = StyleName(v);
                    Change<DxfDBText>(e, "Text style", x => x.TextStyleName = style, places: true);
                }
            );
            t.Real(
                "Oblique",
                "Obliquing",
                () => e.Oblique,
                v =>
                {
                    // Up to 85 degrees either way, or as near a whole turn.
                    double turn = Math.IEEERemainder(v, 2.0 * Math.PI);

                    if (Math.Abs(turn) > (85.0 * Math.PI / 180.0) + 1E-9)
                    {
                        throw Fail();
                    }

                    Change<DxfDBText>(e, "Oblique", x => x.Oblique = CadUnits.NormalizeAngle(v), places: true);
                }
            );
            t.Real(
                "WidthFactor",
                "Width factor",
                () => e.WidthFactor,
                v =>
                {
                    Positive(v);
                    Change<DxfDBText>(e, "Width factor", x => x.WidthFactor = v, places: true);
                }
            );
            Annotative(t, e);
            Plane(t, e, () => e.Normal, () => e.Thickness, (x, v) => x.Thickness = v, (x, n) => x.Normal = n);
        }

        // A new justification leaves the words where they stand, as AutoCAD 2021's property does (vla-put-Alignment does
        // not): the text is held after by the point it was held by, one left, aligned or fitted by its first.
        private void Justified(DxfDBText text, int alignment)
        {
            int was = LispActiveX.AlignmentOf(text);
            bool spanned = was == 3 || was == 5;
            bool spans = alignment == 3 || alignment == 5;

            if (alignment == was)
            {
                return;
            }

            if (spanned && spans)
            {
                LispActiveX.SetAlignment(text, alignment);
                return;
            }

            GeoPoint3 anchor = was == 0 || spanned ? text.Position : text.AlignmentPoint;

            if (alignment == 0)
            {
                LispActiveX.SetAlignment(text, alignment);
                text.Position = anchor;
                return;
            }

            double width = 0.0;

            // How wide the words are, by the measure that fits them: how far before its end they start held by the right.
            if (spans)
            {
                LispActiveX.SetAlignment(text, (int)DxfTextHorizontalMode.TextRight);
                text.AlignmentPoint = anchor;
                LispDrawing.AlignText(Document, text);
                width = (anchor - text.Position).Length;
            }

            LispActiveX.SetAlignment(text, alignment);

            if (spans)
            {
                var along = new GeoVector3(Math.Cos(text.Rotation), Math.Sin(text.Rotation), 0.0);
                text.Position = anchor;
                text.AlignmentPoint = anchor + (along * width);
                return;
            }

            text.AlignmentPoint = anchor;
        }

        private void Definition(Table t, DxfAttributeDefinition e)
        {
            t.Text("Value", "AcString", "Value", () => e.TextString, v => SetWords(e, v));
            t.Text(
                "Tag",
                "AcString",
                "Tag",
                () => e.Tag,
                v =>
                {
                    Change<DxfAttributeDefinition>(e, "Tag", x => SetTag(x, v), places: true);
                }
            );
            t.Text(
                "Prompt",
                "AcString",
                "Prompt",
                () => e.Prompt,
                v => Change<DxfAttributeDefinition>(e, "Prompt", x => x.Prompt = v)
            );
            void Flag(string name, string local, Func<bool> get, Action<DxfAttributeDefinition, bool> set) =>
                t.Flag(name, local, get, on => Change<DxfAttributeDefinition>(e, local, x => set(x, on)));

            Flag("Constant", "Constant", () => e.Constant, (x, on) => x.Constant = on);
            Flag("Invisible", "Invisible", () => e.Invisible, (x, on) => x.Invisible = on);
            Flag("Preset", "Preset", () => e.Preset, (x, on) => x.Preset = on);
            Flag("Verifiable", "Verify", () => e.Verifiable, (x, on) => x.Verifiable = on);
            Flag(
                "LockPositionInBlock",
                "Lock position",
                () => e.LockPositionInBlock,
                (x, on) => x.LockPositionInBlock = on
            );
        }

        // AutoCAD 2021 keeps a tag as typed, "A b c" with its spaces and small letters, which the library's setter refuses:
        // the group is written into the record after the setter has been given a tag it takes.
        private static void SetTag(DxfAttributeDefinition e, string tag)
        {
            if (tag.Length == 0 || tag.IndexOfAny(new[] { '\r', '\n' }) >= 0)
            {
                throw new ArgumentException("A tag is a word on one line.", nameof(tag));
            }

            if (tag.IndexOf(' ') < 0)
            {
                e.Tag = tag;
                return;
            }

            e.Tag = tag.Replace(' ', '_');
            DxfFile file = e.Item.File;
            var groups = file.TailOf(e.Item, 0)
                .Select(g => new KeyValuePair<int, string>(g.TypeCode, g.Value))
                .ToList();
            int at = groups.FindIndex(g => g.Key == 2);

            if (at >= 0)
            {
                groups[at] = new KeyValuePair<int, string>(2, tag);
                file.ReplaceTail(e.Item, 0, groups);
            }
        }

        private void Attribute(Table t, DxfAttributeReference e)
        {
            t.Text("Value", "AcString", "Value", () => e.TextString, v => SetWords(e, v));
            t.Text("Tag", "AcString", "Tag", () => e.Tag);
            t.Flag("Invisible", "Invisible", () => e.Invisible);
            t.Flag("LockPositionInBlock", "Lock position", () => e.LockPositionInBlock);
        }

        private void Paragraph(Table t, DxfMText e)
        {
            void Height(double height)
            {
                Positive(height);
                Change<DxfMText>(e, "Text height", x => x.TextHeight = height);
            }

            double Shown() => IsAnnotative(e) ? throw Fail() : e.TextHeight;

            t.Point(
                "Location",
                "Position",
                () => ShownPoint(e, 10, e.Location),
                p => Change<DxfMText>(e, "Position", x => x.Location = p)
            );
            t.Add(
                "Attachment",
                "AcDbMText::AttachmentPoint",
                "Justify",
                () => (int)e.Attachment,
                v =>
                {
                    var attachment = (DxfAttachmentPoint)Within(Whole(v), 1, 9);
                    Change<DxfMText>(e, "Attachment", x => x.Attachment = attachment);
                }
            );
            t.Text("Contents", "AcString", "Contents", () => e.Contents, v => SetWords(e, v));
            t.Text("Text", "AcString", null, () => e.Text.Replace("\r\n", "\n").Replace("\n", "\r\n"));
            t.Real("TextHeight", "Text height", Shown, Height);
            t.Real("Height", null, Shown, Height);
            TextHeights(t, e, null);
            t.Real(
                "Width",
                "Defined width",
                () => IsAnnotative(e) ? throw Fail() : e.Width,
                v =>
                {
                    // AutoCAD 2021 takes a negative width for none.
                    double width = Math.Max(v, 0.0);

                    // An annotative MTEXT takes it and keeps the widths of its scales.
                    if (!IsAnnotative(e))
                    {
                        Change<DxfMText>(e, "Defined width", x => x.Width = width);
                    }
                }
            );
            t.Real(
                "Rotation",
                "Rotation",
                () =>
                {
                    IReadOnlyDictionary<int, double> n = ShownNumbers(e);
                    return n != null && n.TryGetValue(11, out double x) && n.TryGetValue(21, out double y)
                        ? (Math.Atan2(y, x) + (2.0 * Math.PI)) % (2.0 * Math.PI)
                        : ShownRotation(e, e.Rotation);
                },
                v => Change<DxfMText>(e, "Rotation", x => x.Rotation = CadUnits.NormalizeAngle(v))
            );
            t.Real(
                "LineSpacingFactor",
                "Line space factor",
                () => e.LineSpacingFactor,
                v =>
                {
                    if (!(v >= 0.25) || v > 4.0)
                    {
                        throw Fail();
                    }

                    Change<DxfMText>(e, "Line space factor", x => x.LineSpacingFactor = v);
                }
            );
            t.Real(
                "LineSpaceDistance",
                "Line space distance",
                () => e.LineSpaceDistance,
                v =>
                {
                    Positive(v);
                    Change<DxfMText>(e, "Line space distance", x => x.LineSpaceDistance = v);
                }
            );
            t.Add(
                "LineSpacingStyle",
                "AcDb::LineSpacingStyle",
                "Line space style",
                () => (int)e.LineSpacingStyle,
                v =>
                {
                    var style = (DxfLineSpacingStyle)Within(Whole(v), 1, 2);
                    Change<DxfMText>(e, "Line space style", x => x.LineSpacingStyle = style);
                }
            );
            t.Id(
                "TextStyleId",
                "Style",
                () => StyleHandle(e.TextStyleName),
                v =>
                {
                    string style = StyleName(v);
                    Change<DxfMText>(e, "Text style", x => x.TextStyleName = style);
                }
            );
            // 1 left to right, 3 top to bottom, 5 by style.
            t.Add(
                "FlowDirection",
                "AcDbMText::FlowDirection",
                "Direction",
                () => (int)e.FlowDirection,
                v =>
                {
                    int direction = Whole(v);

                    if (direction != 1 && direction != 3 && direction != 5)
                    {
                        throw Fail();
                    }

                    Change<DxfMText>(e, "Direction", x => x.FlowDirection = (DxfFlowDirection)direction);
                }
            );
            t.Real("ActualWidth", null, () => Measured(() => e.ActualWidth));
            t.Real("ActualHeight", null, () => Measured(() => e.ActualHeight));
            Annotative(t, e);
            Plane(t, e, () => e.Normal, null, null, (x, n) => x.Normal = n);
        }

        private double Measured(Func<double> measure)
        {
            using (new LispActiveX.MeasuringScope(Document))
            {
                return measure();
            }
        }

        #endregion

        #region Blocks, dimensions and the rest

        private void Insert(Table t, DxfBlockReference e)
        {
            GeoVector3 Scales()
            {
                IReadOnlyDictionary<int, double> n = ShownNumbers(e);
                GeoVector3 kept = e.ScaleFactors;
                return n == null
                    ? kept
                    : new GeoVector3(
                        n.TryGetValue(41, out double x) ? x : kept.X,
                        n.TryGetValue(42, out double y) ? y : kept.Y,
                        n.TryGetValue(43, out double z) ? z : kept.Z
                    );
            }

            void Scale(double x, double y, double z)
            {
                if (x == 0.0 || y == 0.0 || z == 0.0)
                {
                    throw Fail();
                }

                Change<DxfBlockReference>(e, "Scale", r =>
                {
                    var scales = new GeoVector3(x, y, z);

                    try
                    {
                        r.ScaleFactors = scales;
                    }
                    // AutoCAD 2021 takes 1e300 on a reference with attributes: the scales are written and the
                    // attributes, which no number places there, are left where they stand.
                    catch (ArgumentException) when (r.ScaleFactors.Equals(scales)) { }
                });
            }

            t.Point(
                "Position",
                "Insertion point",
                () => ShownPoint(e, 10, e.Position, e.Normal),
                p => Change<DxfBlockReference>(e, "Position", x => x.Position = p)
            );
            t.Real(
                "Rotation",
                "Rotation",
                () => ShownRotation(e, e.Rotation),
                v => Change<DxfBlockReference>(e, "Rotation", x => x.Rotation = CadUnits.NormalizeAngle(v))
            );
            t.Add(
                "ScaleFactors",
                null,
                null,
                () =>
                {
                    GeoVector3 s = Scales();
                    return List(new GeoPoint3(s.X, s.Y, s.Z));
                },
                v =>
                {
                    GeoPoint3 s = PointOf(v);
                    Scale(s.X, s.Y, s.Z);
                }
            );
            t.Real("ScaleFactors/X", "Scale X", () => Scales().X, v => Scale(v, Scales().Y, Scales().Z));
            t.Real("ScaleFactors/Y", "Scale Y", () => Scales().Y, v => Scale(Scales().X, v, Scales().Z));
            t.Real("ScaleFactors/Z", "Scale Z", () => Scales().Z, v => Scale(Scales().X, Scales().Y, v));
            t.Id("BlockTableRecord", null, () => e.BlockTableRecord?.Handle);
            t.Text("BlockTableRecord/Name", "const ACHAR*", "Name", () => e.BlockTableRecord?.Name);
            t.Flag("Annotative", "Annotative", () => IsAnnotative(e));
            Plane(t, e, () => e.Normal, null, null, (x, n) => x.Normal = n);

            // Each attribute by its tag, where the tag is not a property already.
            foreach (DxfAttributeReference attribute in e.AttributeCollection)
            {
                if (!attribute.IsErased && !t.Properties.Exists(p => Same(p.Name, attribute.Tag)))
                {
                    t.Text(attribute.Tag, "AcString", null, () => attribute.TextString, v => SetWords(attribute, v));
                }
            }
        }

        private void Dimension(Table t, DxfDimension e)
        {
            void Redraw<TDimension>(string label, Action<TDimension> change)
                where TDimension : DxfDimension => Change<TDimension>(e, label, x =>
                {
                    change(x);

                    if (x.DimBlock != null && x.DimBlock.IsAnonymous && !CadCommands.Redraw(x, Document.Database))
                    {
                        throw new InvalidOperationException("The dimension cannot be drawn.");
                    }
                });

            // AutoCAD 2021 gives no measurement of an angle or of an arc.
            t.Real("Measurement", "Measurement", () =>
                e is DxfLineAngularDimension2 || e is DxfPoint3AngularDimension || e is DxfArcDimension
                    ? throw Fail()
                    : e.Measurement
            );
            t.Text(
                "DimensionText",
                "AcString",
                "Text override",
                () => e.DimensionText,
                v => Redraw<DxfDimension>("Text override", x => x.DimensionText = v)
            );
            t.Id(
                "DimensionStyle",
                "Dim style",
                () => e.DimensionStyle?.Handle,
                v =>
                {
                    DxfDimStyleTableRecord style = Document.Database.DimStyleTable.FirstOrDefault(r =>
                        Same(r.Handle, v)
                    ) ?? throw Fail();
                    // AutoCAD 2021 drops the overrides, given the style the dimension has too.
                    Redraw<DxfDimension>("Dim style", x =>
                    {
                        x.DimensionStyleName = style.Name;
                        x.SetFromStyle();
                    });
                }
            );
            t.Point(
                "TextPosition",
                "Text position",
                () => ShownPoint(e, 11, e.TextPosition, e.Normal),
                p => Redraw<DxfDimension>("Text position", x =>
                    {
                        x.TextPosition = p;

                        // With DIMTMOVE 0 the dimension line goes with the words, as AutoCAD 2021 moves it.
                        if (x.GetDimstyleData().Dimtmove == 0)
                        {
                            PutLineThrough(x, p);
                        }
                    })
            );
            t.Real(
                "TextRotation",
                "Text rotation",
                () => ShownTurn(e),
                v => Redraw<DxfDimension>("Text rotation", x => x.TextRotation = v)
            );

            if (e is DxfRotatedDimension rotated)
            {
                t.Point(
                    "XLine1Point",
                    null,
                    () => ShownPoint(e, 13, rotated.XLine1Point),
                    p => Redraw<DxfRotatedDimension>("Dimension", x => x.XLine1Point = p)
                );
                t.Point(
                    "XLine2Point",
                    null,
                    () => ShownPoint(e, 14, rotated.XLine2Point),
                    p => Redraw<DxfRotatedDimension>("Dimension", x => x.XLine2Point = p)
                );
                t.Point(
                    "DimLinePoint",
                    null,
                    () => ShownPoint(e, 10, rotated.DimLinePoint),
                    p => Redraw<DxfRotatedDimension>("Dimension", x => PutLineThrough(x, p))
                );
                t.Real(
                    "Rotation",
                    null,
                    () => rotated.Rotation,
                    v => Redraw<DxfRotatedDimension>("Rotation", x => x.Rotation = v)
                );
            }

            if (e is DxfAlignedDimension aligned)
            {
                t.Point(
                    "XLine1Point",
                    null,
                    () => ShownPoint(e, 13, aligned.XLine1Point),
                    p => Redraw<DxfAlignedDimension>("Dimension", x => x.XLine1Point = p)
                );
                t.Point(
                    "XLine2Point",
                    null,
                    () => ShownPoint(e, 14, aligned.XLine2Point),
                    p => Redraw<DxfAlignedDimension>("Dimension", x => x.XLine2Point = p)
                );
                t.Point(
                    "DimLinePoint",
                    null,
                    () => ShownPoint(e, 10, aligned.DimLinePoint),
                    p => Redraw<DxfAlignedDimension>("Dimension", x => PutLineThrough(x, p))
                );
            }

            Annotative(t, e);

            // The dimension variables: what the style and the dimension's overrides make, and a write is an override.
            Variables(t, () => e.GetDimstyleData(), (variable, value) => Redraw<DxfDimension>(variable.Name, x =>
                    {
                        DxfDimStyleTableRecord data = x.GetDimstyleData();
                        data.Keep(variable, value);
                        x.SetDimstyleData(data);
                    }));
        }

        // Puts the dimension line of a rotated or aligned dimension through a point: its point on the line (group 10) is that of
        // the second extension line, as AutoCAD 2021 keeps it, (0, 545) under a line from (0, 500) to (100, 500) kept (100, 545).
        private static void PutLineThrough(DxfDimension dimension, GeoPoint3 through)
        {
            GeoVector3 along;
            GeoPoint3 foot;

            if (dimension is DxfRotatedDimension rotated)
            {
                GeoPoint3 ahead = DxfEntity.OcsToWorld(
                    dimension.Normal,
                    new GeoPoint3(Math.Cos(rotated.Rotation), Math.Sin(rotated.Rotation), 0.0)
                );
                along = new GeoVector3(ahead.X, ahead.Y, ahead.Z);
                foot = rotated.XLine2Point;
            }
            else if (dimension is DxfAlignedDimension aligned)
            {
                along = aligned.XLine2Point - aligned.XLine1Point;
                foot = aligned.XLine2Point;
            }
            else
            {
                return;
            }

            GeoVector3 across = dimension.Normal.CrossProduct(along);

            if (!(across.Length > 0.0))
            {
                return;
            }

            across *= 1.0 / across.Length;
            GeoPoint3 at = foot + (across * (through - foot).DotProduct(across));

            if (dimension is DxfRotatedDimension line)
            {
                line.DimLinePoint = at;
            }
            else
            {
                ((DxfAlignedDimension)dimension).DimLinePoint = at;
            }
        }

        private void Variables(Table t, Func<DxfDimStyleTableRecord> read, Action<DxfDimVariable, object> write)
        {
            DxfDimStyleTableRecord data = read();

            foreach (DxfDimVariable variable in DxfDimVariable.All)
            {
                DxfDimVariable v = variable;
                Action<object> Writer(Func<object, object> make) =>
                    write == null ? (Action<object>)null : given => write(v, make(given));

                switch (v.Kind)
                {
                    case DxfDimKind.Real:
                    case DxfDimKind.Angle:
                        t.Add(
                            v.Name,
                            "double",
                            null,
                            () => (double)data.Get(v),
                            Writer(o =>
                            {
                                // What AutoCAD 2021 refuses: a negative DIMTXT, DIMASZ or DIMSCALE, a DIMTXT of nought.
                                double number = Number(o);
                                DxfDatabase.CheckEntityDimRange(v, number, "value");
                                return number;
                            })
                        );
                        break;
                    case DxfDimKind.Whole:
                        t.Add(
                            v.Name,
                            "int",
                            null,
                            () => (int)data.Get(v),
                            Writer(o =>
                            {
                                int whole = Whole(o);
                                DxfDatabase.CheckDimRange(v, whole, "value");
                                return whole;
                            })
                        );
                        break;
                    case DxfDimKind.Flag:
                        t.Add(v.Name, "bool", null, () => (bool)data.Get(v) ? 1 : 0, Writer(o => Whole(o) == 1));
                        break;
                    case DxfDimKind.Colour:
                        t.Add(
                            v.Name,
                            "AcCmColor",
                            null,
                            () => ColorValue((DxfColor)data.Get(v)),
                            Writer(o => ColorFrom(o))
                        ).Shown = () => ColorShown((DxfColor)data.Get(v));
                        break;
                    case DxfDimKind.Weight:
                        t.Add(
                            v.Name,
                            "AcDb::LineWeight",
                            null,
                            () => (int)(DxfLineWeight)data.Get(v),
                            Writer(o => (DxfLineWeight)Within(Whole(o), -3, 211))
                        );
                        break;
                    case DxfDimKind.Letter:
                        t.Add(
                            v.Name,
                            "ACHAR",
                            null,
                            () => ((char)data.Get(v)).ToString(),
                            Writer(o => o is string s && s.Length == 1 ? (object)s[0] : throw Fail())
                        );
                        break;
                    case DxfDimKind.Text:
                        t.Add(
                            v.Name,
                            "const ACHAR*",
                            null,
                            () => (string)data.Get(v) ?? string.Empty,
                            Writer(o => o as string ?? throw Fail())
                        );
                        break;
                    default:
                        // Arrowheads, linetypes and the text style: read, by the record's name.
                        t.Add(v.Name, "AcDbObjectId", null, () =>
                            data.Get(v) is DxfSymbolTableRecord r ? new LispEntityName(r.Handle) : throw Fail()
                        );
                        break;
                }
            }
        }

        private void Hatch(Table t, DxfHatch e)
        {
            t.Flag("Associative", "Associative", () => e.Associative);
            t.Real("Area", "Area", () => e.Area);
            t.Real(
                "Elevation",
                "Elevation",
                () => e.Elevation,
                v => Change<DxfHatch>(e, "Elevation", x => x.Elevation = v)
            );
            t.Text("PatternName", "const ACHAR*", "Pattern name", () => e.PatternName);
            t.Real(
                "PatternScale",
                "Scale",
                () => e.PatternScale,
                v =>
                {
                    Positive(v);
                    Change<DxfHatch>(e, "Scale", x => x.PatternScale = v);
                }
            );
            t.Real(
                "PatternAngle",
                "Angle",
                () => e.PatternAngle,
                v => Change<DxfHatch>(e, "Angle", x => x.PatternAngle = v)
            );
            t.Flag("PatternDouble", "Double", () => e.PatternDouble);
            t.Add("PatternType", "AcDbHatch::HatchPatternType", "Type", () => (int)e.PatternType);
            t.Add("HatchStyle", "AcDbHatch::HatchStyle", "Island detection style", () => (int)e.HatchStyle);
            t.Add("HatchObjectType", "AcDbHatch::HatchObjectType", null, () => (int)e.HatchObjectType);
            t.Add("NumberOfLoops", "int", null, () => e.NumberOfLoops);
            Annotative(t, e);
            Plane(t, e, () => e.Normal, null, null, (x, n) => x.Normal = n);
        }

        private void Leader(Table t, DxfLeader e)
        {
            t.Add("NumVertices", "int", null, () => e.NumVertices);
            t.Point("FirstVertex", null, () => e.FirstVertex);
            t.Point("LastVertex", null, () => e.LastVertex);
            t.Flag("HasArrowHead", null, () => e.HasArrowHead);
            DimensionStyle<DxfLeader>(t, e, () => e.DimensionStyleName, (x, name) => x.DimensionStyleName = name);
            Annotative(t, e);
        }

        // The dimension style of a leader or a tolerance by its id, what it overrides kept, as AutoCAD 2021 keeps it.
        private void DimensionStyle<T>(Table t, DxfEntity e, Func<string> read, Action<T, string> write)
            where T : DxfEntity =>
            t.Id(
                "DimensionStyle",
                "Dim style",
                () =>
                    Document.Database.DimStyleTable.Has(read()) ? Document.Database.DimStyleTable[read()].Handle : null,
                v =>
                {
                    string name = Document.Database.DimStyleTable.FirstOrDefault(r => Same(r.Handle, v))?.Name
                        ?? throw Fail();
                    Change<T>(e, "Dim style", x => write(x, name));
                }
            );

        private void MultiLeader(Table t, DxfMLeader e)
        {
            void Length(string name, string local, Func<double> get, Action<DxfMLeader, double> set) =>
                t.Real(name, local, get, v =>
                {
                    double length = v >= 0.0 ? v : throw Fail();
                    Change<DxfMLeader>(e, local, x => set(x, length));
                });

            Length("ArrowSize", "Arrowhead Size", () => e.ArrowSize, (x, v) => x.ArrowSize = v);
            Length("DoglegLength", "Landing distance", () => e.DoglegLength, (x, v) => x.DoglegLength = v);
            Length("LandingGap", "Landing gap", () => e.LandingGap, (x, v) => x.LandingGap = v);
            t.Flag(
                "EnableLanding",
                null,
                () => e.EnableLanding,
                v => Change<DxfMLeader>(e, "Landing", x => x.EnableLanding = v)
            );
            t.Flag(
                "EnableDogleg",
                "Horizontal Landing",
                () => e.EnableDogleg,
                v => Change<DxfMLeader>(e, "Horizontal landing", x => x.EnableDogleg = v)
            );
            t.Add("ContentType", "AcDbMLeaderStyle::ContentType", null, () => (int)e.ContentType);
            t.Add("LeaderLineType", "AcDbMLeaderStyle::LeaderType", "Leader type", () => (int)e.LeaderLineType);
            t.Real(
                "ScaleFactor",
                "Overall scale",
                () => e.Scale,
                v =>
                {
                    Positive(v);
                    Change<DxfMLeader>(e, "Overall scale", x => x.Scale = v);
                }
            );
            t.Point(
                "TextLocation",
                null,
                () => e.TextLocation,
                p => Change<DxfMLeader>(e, "Text location", x => x.TextLocation = p)
            );
            t.Text(
                "MText/Contents",
                "AcString",
                "Contents",
                () => e.MText?.Contents ?? throw Fail(),
                v => Palette(e, "Contents", v)
            );
            MultiLeaderWords(t, e);
            t.Flag(
                "ExtendLeaderToText",
                "Leader extension",
                () => e.ExtendLeaderToText,
                v => Change<DxfMLeader>(e, "Leader extension", x => x.ExtendLeaderToText = v)
            );
            Annotative(t, e);
        }

        // The words of a multileader, in the ranges AutoCAD 2021 takes: a height above nought, a width below nought as
        // nought, a spacing factor from 0.25 to 4 (a distance is that factor of five thirds of the height), a spacing style
        // of 1 or 2.
        private void MultiLeaderWords(Table t, DxfMLeader e)
        {
            DxfMText Words() => e.MText ?? throw Fail();
            void Write(string label, Action<DxfMText> change)
            {
                _ = Words();
                Change<DxfMLeader>(e, label, x => CadPropertyEditor.EditWords(x, change));
            }

            double Factor(double factor) => factor >= 0.25 - 1E-12 && factor <= 4.0 + 1E-12 ? factor : throw Fail();

            t.Real(
                "MText/TextHeight",
                "Height",
                () => Words().TextHeight,
                v =>
                {
                    Positive(v);
                    Write("Text height", w => w.TextHeight = v);
                }
            );
            t.Real(
                "MText/Width",
                "Width",
                () => Words().Width,
                v => Write("Text width", w => w.Width = Math.Max(0.0, v))
            );
            t.Real(
                "MText/LineSpacingFactor",
                "Line space factor",
                () => Words().LineSpacingFactor,
                v =>
                {
                    double factor = Factor(v);
                    Write("Line spacing factor", w => w.LineSpacingFactor = factor);
                }
            );
            t.Real(
                "MText/LineSpaceDistance",
                "Line space distance",
                () => Words().LineSpaceDistance,
                v =>
                {
                    double factor = Factor(v / (Words().TextHeight * 5.0 / 3.0));
                    Write("Line spacing factor", w => w.LineSpacingFactor = factor);
                }
            );
            t.Add(
                "MText/LineSpacingStyle",
                "AcDb::LineSpacingStyle",
                "Line space style",
                () => (int)Words().LineSpacingStyle,
                v =>
                {
                    var style = (DxfLineSpacingStyle)Within(Whole(v), 1, 2);
                    Write("Line spacing style", w => w.LineSpacingStyle = style);
                }
            );
            // Read only: the library keeps no flow direction for a multileader's words.
            t.Add("MText/FlowDirection", "AcDbMText::FlowDirection", "Direction", () => (int)Words().FlowDirection);
            t.Flag(
                "MText/BackgroundFill",
                "Background mask",
                () => Words().BackgroundFill,
                v => Write("Background mask", w => w.BackgroundFill = v)
            );
        }

        private void Grid(Table t, DxfTable e)
        {
            t.Add("NumRows", "int", "Rows", () => e.NumRows);
            t.Add("NumColumns", "int", "Columns", () => e.NumColumns);
            // AutoCAD 2021 takes a number for Rotation, gives none back, and the table stays as it lies.
            t.Add("Rotation", null, null, null, v => Number(v));
            // The library gives a table's place and turn no setter: it is moved and turned as a whole.
            t.Point(
                "Position",
                "Insertion point",
                () => e.Position,
                p =>
                    Grid(e, "Insertion point", x => x.TransformBy(GeoTransform3.Translation(x.Position.GetVectorTo(p))))
            );
            // 0 flows down and 1 up, AutoCAD 2021's numbers. The library has no setter for it.
            t.Add("FlowDirection", "AcDb::FlowDirection", "Direction", () =>
                e.FlowDirection == DxfFlowDirection.BottomToTop ? 1 : 0
            );
            t.Point(
                "Direction",
                null,
                () => new GeoPoint3(e.Direction.X, e.Direction.Y, e.Direction.Z),
                p =>
                {
                    var along = new GeoVector3(p.X, p.Y, p.Z);
                    GeoVector3 to = along.Length > 0.0 ? along.Normalize() : throw Fail();
                    Grid(e, "Direction", x => Turn(x, to));
                }
            );
            t.Id(
                "TableStyle",
                "Table style",
                () => CadTableStyleEditor.Find(Document.Database, e.TableStyleName)?.Handle,
                v =>
                {
                    string style = CadTableStyleEditor
                        .Styles(Document.Database)
                        .FirstOrDefault(n => Same(CadTableStyleEditor.Find(Document.Database, n)?.Handle, v))
                        ?? throw Fail();
                    Palette(e, "Table style", style);
                }
            );
            // The columns and rows are scaled to the size given, none below what its words need, as AutoCAD 2021 scales them:
            // columns of 5, 5 and 15 given a width of 60 are 12, 12 and 36.
            t.Real(
                "Width",
                "Table width",
                () => e.Width,
                v =>
                {
                    double factor = Positive(v) / e.Width;
                    Edit(() =>
                        CadTableEditor.SetColumnWidths(
                            Document,
                            e.Item.Handle,
                            0,
                            Enumerable.Range(0, e.NumColumns).Select(i => e.ColumnWidth(i) * factor).ToList()
                        )
                    );
                }
            );
            t.Real(
                "Height",
                "Table height",
                () => e.Height,
                v =>
                {
                    double factor = Positive(v) / e.Height;
                    Edit(() =>
                        CadTableEditor.SetRowHeights(
                            Document,
                            e.Item.Handle,
                            0,
                            Enumerable.Range(0, e.NumRows).Select(i => e.RowHeight(i) * factor).ToList()
                        )
                    );
                }
            );

            void Sizes(
                string name,
                string type,
                string member,
                int count,
                Func<int, double> get,
                Action<int, double> set
            )
            {
                int Index(object[] a) =>
                    a.Length >= 4 && Same(a[3] as string, member) ? Within(Whole(a[2]), 0, count - 1) : throw Fail();

                t.Add(name, type, null, null).Items = new Collection
                {
                    // AutoCAD 2021 answers nil for one past the end.
                    Get = a =>
                        a.Length >= 4 && a[2] is int past && past >= count && Same(a[3] as string, member)
                            ? (object)null
                            : get(Index(a)),
                    Set = a =>
                    {
                        int i = Index(a);
                        double size = Positive(a.Length >= 5 ? Number(a[4]) : throw Fail());
                        set(i, size);
                    },
                };
            }

            // AutoCAD 2021 sets the row or column named and every one after it, and reads the last, whatever the index.
            string handle = e.Item.Handle;
            Sizes(
                "Rows",
                "AcRow",
                "Height",
                e.NumRows,
                _ => e.RowHeight(e.NumRows - 1),
                (i, size) =>
                    Edit(() =>
                        CadTableEditor.SetRowHeights(
                            Document,
                            handle,
                            i,
                            Enumerable.Repeat(size, e.NumRows - i).ToArray()
                        )
                    )
            );
            Sizes(
                "Columns",
                "AcColumn",
                "Width",
                e.NumColumns,
                _ => e.ColumnWidth(e.NumColumns - 1),
                (i, size) =>
                    Edit(() =>
                        CadTableEditor.SetColumnWidths(
                            Document,
                            handle,
                            i,
                            Enumerable.Repeat(size, e.NumColumns - i).ToArray()
                        )
                    )
            );

            // The words of a cell are read; AutoCAD 2021 refused to set them. An empty cell, and one that is not there, is nil.
            t.Add("Cells", "AcCellRange", null, null).Items = new Collection
            {
                Get = a =>
                {
                    if (a.Length != 5 || !Same(a[4] as string, "TextString"))
                    {
                        throw Fail();
                    }

                    int row = Whole(a[2]);
                    int column = Whole(a[3]);
                    string words =
                        row >= 0 && row < e.NumRows && column >= 0 && column < e.NumColumns
                            ? e.TextString(row, column)
                            : null;
                    return string.IsNullOrEmpty(words) ? null : words;
                },
                Set = a => throw Fail(),
            };
        }

        // A 3DSOLID's primitive by AutoCAD 2021's names: the sizes its kind has, and of any solid whether it is one.
        private void Solid(Table t, DxfUnknownEntity e)
        {
            DxfSolidPrimitive made = CadSolids.PrimitiveOf(e);
            t.Flag("IsPrimitive", null, () => made != null);
            t.Text("SolidType", "AcString", "Solid type", () =>
                made != null ? made.SolidType.ToString() : throw Fail()
            );

            if (made == null)
            {
                return;
            }

            void Set(string label, Action<DxfSolidPrimitive> change)
            {
                // Tried on a copy of the history first: a number refused inside the change would leave an undo step.
                try
                {
                    change(Now());
                }
                catch (ArgumentOutOfRangeException)
                {
                    throw Fail();
                }

                Change<DxfUnknownEntity>(e, label, x => CadSolids.ChangePrimitive(x, change));
            }

            // The primitive is read anew for every value: a set before it has made the body again.
            DxfSolidPrimitive Now() => CadSolids.PrimitiveOf(e) ?? throw Fail();

            foreach (CadSolids.Size size in CadSolids.Sizes)
            {
                if (!double.IsNaN(size.Get(made)))
                {
                    t.Real(size.Name, size.Label, () => size.Get(Now()), v => Set(size.Label, p => size.Set(p, v)));
                }
            }

            if (made.Sides > 0)
            {
                t.Add("Sides", "int", "Sides", () => Now().Sides, v => Set("Sides", p => p.Sides = Whole(v)));
            }

            t.Point(
                "SolidPosition",
                "Position",
                () => Now().SolidPosition,
                v => Set("Position", p => p.SolidPosition = v)
            );
            t.Flag(
                "ShowHistory",
                "Show History",
                () => Now().ShowHistory,
                v => Set("Show History", p => p.ShowHistory = v)
            );
            t.Flag(
                "RecordHistory",
                "Record History",
                () => Now().RecordHistory,
                v => Set("Record History", p => p.RecordHistory = v)
            );
            t.Flag("ShowHistoryEditable", null, () => true);
        }

        // The properties of a broken table, by AutoCAD 2021's names; the flow is 1 right, 2 down, 4 left, and BreakOptions
        // the flags of the others together.
        private void Breaks(Table t, DxfTable e)
        {
            // Refused before the change, so that no step is left.
            void Change(string local, Action<DxfTable> change)
            {
                if (!Document.Database.File.Supports(1021))
                {
                    throw Fail();
                }

                Grid(e, local, change);
            }

            void Flag(string name, string local, Func<bool> get, Action<DxfTable, bool> set) =>
                t.Flag(name, local, get, v => Change(local, x => set(x, v)));

            void Length(string name, string local, Func<double> get, Action<DxfTable, double> set) =>
                t.Real(name, local, get, v =>
                {
                    if (!(v >= 0.0))
                    {
                        throw Fail();
                    }

                    Change(local, x => set(x, v));
                });

            Flag("BreakEnabled", "Enabled", () => e.BreakEnabled, (x, v) => x.BreakEnabled = v);
            t.Add(
                "BreakFlowDirection",
                "AcDb::TableBreakFlowDirection",
                "Direction",
                () => CadTableEditor.FlowNumber(e.BreakFlowDirection),
                v =>
                {
                    DxfTableBreakFlowDirection way = CadTableEditor.FlowOf(Whole(v)) ?? throw Fail();
                    Change("Direction", x => x.BreakFlowDirection = way);
                }
            );
            t.Add(
                "BreakOptions",
                "AcDb::TableBreakOption",
                null,
                () =>
                    (e.BreakEnabled ? 1 : 0)
                    | (e.RepeatTopLabels ? 2 : 0)
                    | (e.RepeatBottomLabels ? 4 : 0)
                    | (e.AllowManualPositions ? 8 : 0)
                    | (e.AllowManualHeights ? 16 : 0),
                v =>
                {
                    int flags = Whole(v);

                    if (flags < 0 || flags > 31)
                    {
                        throw Fail();
                    }

                    Change("BreakOptions", x =>
                    {
                        x.BreakEnabled = (flags & 1) != 0;
                        x.RepeatTopLabels = (flags & 2) != 0;
                        x.RepeatBottomLabels = (flags & 4) != 0;
                        x.AllowManualPositions = (flags & 8) != 0;
                        x.AllowManualHeights = (flags & 16) != 0;
                    });
                }
            );
            Length("BreakSpacing", "Spacing", () => e.BreakSpacing, (x, v) => x.BreakSpacing = v);
            Flag("RepeatTopLabels", "Repeat top labels", () => e.RepeatTopLabels, (x, v) => x.RepeatTopLabels = v);
            Flag(
                "RepeatBottomLabels",
                "Repeat bottom labels",
                () => e.RepeatBottomLabels,
                (x, v) => x.RepeatBottomLabels = v
            );
            Flag(
                "AllowManualPositions",
                "Manual positions",
                () => e.AllowManualPositions,
                (x, v) => x.AllowManualPositions = v
            );
            Flag(
                "AllowManualHeights",
                "Manual heights",
                () => e.AllowManualHeights,
                (x, v) => x.AllowManualHeights = v
            );
            Length("TableBreakHeight", "Break height", () => e.TableBreakHeight, (x, v) => x.TableBreakHeight = v);
        }

        // A change of a table that redraws its picture.
        private void Grid(DxfTable e, string label, Action<DxfTable> change) => Change<DxfTable>(e, label, x =>
            {
                change(x);
                CadTableEditor.Redraw(x, Document);
            });

        // The table turned about its insertion point so that its rows run along a direction of its plane.
        private static void Turn(DxfTable table, GeoVector3 to)
        {
            GeoVector3 from = table.Direction;
            double angle = Math.Atan2(from.CrossProduct(to).DotProduct(table.Normal), from.DotProduct(to));
            table.TransformBy(GeoTransform3.RotationAxis(table.Position, table.Normal, angle));
        }

        private void Viewport(Table t, DxfViewport e)
        {
            void Size(string name, string local, Func<double> get, Action<DxfViewport, double> set) =>
                t.Real(name, local, get, v =>
                {
                    Positive(v);
                    Change<DxfViewport>(e, local ?? name, x => set(x, v));
                });

            t.Point(
                "CenterPoint",
                "Center",
                () => e.CenterPoint,
                p => Change<DxfViewport>(e, "Center", x => x.CenterPoint = p)
            );
            Size("Width", "Width", () => e.Width, (x, v) => x.Width = v);
            Size("Height", "Height", () => e.Height, (x, v) => x.Height = v);
            Size("ViewHeight", null, () => e.ViewHeight, (x, v) => x.ViewHeight = v);
            Size("CustomScale", "Custom scale", () => e.CustomScale, (x, v) => x.CustomScale = v);
            Size("LensLength", null, () => e.LensLength, (x, v) => x.LensLength = v);
            t.Point(
                "ViewCenter",
                null,
                () => new GeoPoint3(e.ViewCenter.X, e.ViewCenter.Y, 0.0),
                p => Change<DxfViewport>(e, "View center", x => x.ViewCenter = new GeoPoint2(p.X, p.Y)),
                flat: true
            );
            t.Real("TwistAngle", null, () => e.TwistAngle, v => Change<DxfViewport>(e, "Twist", x => x.TwistAngle = v));
            t.Flag(
                "Locked",
                "Display locked",
                () => e.Locked,
                v => Change<DxfViewport>(e, "Locked", x => x.Locked = v)
            );
            t.Flag("On", "On", () => e.On, v => Change<DxfViewport>(e, "On", x => x.On = v));
        }

        #endregion

        #region Layers and styles

        private Table Record(DxfSymbolTableRecord record, string className)
        {
            var t = new Table { ClassName = className };
            t.Text("ClassName", "AcString", null, () => string.Empty);
            t.Add("Handle", "AcDbHandle", null, () => null).Shown = () => record.Handle.ToLowerInvariant();
            t.Text("LocalizedName", "AcString", null, () => string.Empty);
            t.Id("ObjectId", null, () => record.Handle);
            t.Id("OwnerId", null, () => record.OwnerHandle);
            return t;
        }

        private Table LayerTable(DxfLayerTableRecord layer)
        {
            Table t = Record(layer, "AcDbLayerTableRecord");
            string name = layer.Name;
            DxfDatabase database = Document.Database;

            t.Text(
                "Name",
                "const ACHAR*",
                "Name",
                () => name,
                v => Edit(() => CadLayerEditor.Rename(Document, name, v))
            );
            t.Add(
                "Color",
                "AcCmColor",
                "Color",
                () => ColorValue(layer.Color),
                v =>
                {
                    DxfColor color = ColorFrom(v, offTaken: true);

                    // A layer has a color of its own: AutoCAD 2021 takes BYLAYER and BYBLOCK and changes nothing.
                    if (!color.IsByLayer && !color.IsByBlock)
                    {
                        Edit(() => CadLayerEditor.SetColor(Document, name, color));

                        // Group 62 is written as given: a number below nought is the color of a layer that is off, and
                        // any other color turns it on again.
                        bool off =
                            v is int number && number < 0
                            || v is string words && words.TrimStart().StartsWith("-", StringComparison.Ordinal);

                        if (layer.IsOff != off)
                        {
                            Edit(() => CadLayerEditor.SetOn(Document, name, !off));
                        }
                    }
                }
            ).Shown = () => ColorShown(layer.Color);
            t.Add(
                "LineWeight",
                "AcDb::LineWeight",
                "Lineweight",
                () => (int)layer.LineWeight,
                v =>
                {
                    DxfLineWeight weight = WeightFrom(v);

                    // AutoCAD 2021 takes ByLayer and ByBlock for a layer through this too, which its Layer manager does not.
                    Edit(() =>
                        weight == DxfLineWeight.ByLayer || weight == DxfLineWeight.ByBlock
                            ? Document.ApplyEdit(
                                "LAYER",
                                new[]
                                {
                                    new CadEditRecord(
                                        CadEditRecordKind.TableChanged,
                                        null,
                                        "Lineweight of " + name,
                                        layer.LineWeight.ToString(),
                                        weight.ToString()
                                    )
                                    {
                                        IsLayerLook = true,
                                    },
                                },
                                s =>
                                {
                                    // The library's setter refuses them; the record is given its group 370.
                                    DxfLayerTableRecord written = s.Database.LayerTable[name];
                                    SetCode(written.Item, 370, (int)weight);
                                }
                            )
                            : CadLayerEditor.SetLineWeight(Document, name, weight)
                    );
                }
            );
            t.Id(
                "LinetypeObjectId",
                "Linetype",
                () =>
                    database.LinetypeTable.Has(layer.LinetypeName)
                        ? database.LinetypeTable[layer.LinetypeName].Handle
                        : null,
                v =>
                {
                    string linetype = database.LinetypeTable.FirstOrDefault(r => Same(r.Handle, v))?.Name
                        ?? throw Fail();
                    Edit(() => CadLayerEditor.SetLinetype(Document, name, linetype));
                }
            );
            t.Flag("IsOff", "On", () => layer.IsOff, v => Edit(() => CadLayerEditor.SetOn(Document, name, !v)));
            t.Flag(
                "IsFrozen",
                "Freeze",
                () => layer.IsFrozen,
                v => Edit(() => CadLayerEditor.SetFrozen(Document, name, v))
            );
            t.Flag(
                "IsLocked",
                "Lock",
                () => layer.IsLocked,
                v => Edit(() => CadLayerEditor.SetLocked(Document, name, v))
            );
            t.Flag(
                "IsPlottable",
                "Plot",
                () => layer.IsPlottable,
                v => Edit(() => CadLayerEditor.SetPlottable(Document, name, v))
            );
            t.Text(
                "Description",
                "AcString",
                "Description",
                () => layer.Description,
                v => Edit(() => CadLayerEditor.SetDescription(Document, name, v))
            );
            t.Text("PlotStyleName", "AcString", "Plot Style", () => layer.PlotStyleName);
            return t;
        }

        // Runs an editor's change of a table record as one step of the routine.
        private void Edit(Func<CadEditResult> edit)
        {
            _session.OpenLispStep();

            if (!edit().Succeeded)
            {
                throw Fail();
            }
        }

        private Table StyleTable(DxfTextStyleTableRecord style)
        {
            Table t = Record(style, "AcDbTextStyleTableRecord");
            string name = style.Name;

            // The font before: a record with no old value reads as a style added, which nothing drawn before reads.
            void Write(Action<DxfTextStyleTableRecord> change) =>
                Edit(() =>
                    Document.ApplyEdit(
                        "STYLE",
                        new[]
                        {
                            new CadEditRecord(
                                CadEditRecordKind.TableChanged,
                                null,
                                "Text style " + name,
                                style.FileName ?? string.Empty,
                                style.FileName ?? string.Empty
                            ),
                        },
                        s => change(s.Database.TextStyleTable[name])
                    )
                );

            double Size(double v) => v >= 0.0 ? v : throw Fail();

            t.Text(
                "Name",
                "const ACHAR*",
                "Name",
                () => name,
                v => Edit(() => CadTextStyleEditor.Rename(Document, name, v))
            );
            t.Text("FileName", "const ACHAR*", null, () => style.FileName, v => Write(x => x.FileName = v));
            t.Text(
                "BigFontFileName",
                "const ACHAR*",
                null,
                () => style.BigFontFileName,
                v => Write(x => x.BigFontFileName = v)
            );
            // Bit 1 of group 70; the library gives it no setter.
            t.Flag(
                "IsShapeFile",
                null,
                () => style.IsShapeFile,
                v =>
                    Write(x =>
                    {
                        int flags = x
                            .Item.File.OwnGroupsOf(x.Item, 0)
                            .Where(g => g.TypeCode == 70)
                            .Select(g => int.Parse(g.Value, CultureInfo.InvariantCulture))
                            .FirstOrDefault();
                        SetCode(x.Item, 70, v ? flags | 1 : flags & ~1);
                    })
            );
            t.Flag("IsVertical", null, () => style.IsVertical, v => Write(x => x.IsVertical = v));
            t.Flag(
                "Annotative",
                "Annotative",
                () => style.Annotative == DxfAnnotativeStates.True,
                v =>
                {
                    if (!CadTextStyleEditor.CanBeAnnotative(Document.Database))
                    {
                        throw Fail();
                    }

                    Write(x => x.Annotative = v ? DxfAnnotativeStates.True : DxfAnnotativeStates.False);
                }
            );
            t.Add(
                "FlagBits",
                "unsigned char",
                null,
                () => (int)style.FlagBits,
                v =>
                {
                    // Backwards (2) and upside down (4): the library holds no other bit.
                    int bits = Whole(v) is int given && (given & ~6) == 0 ? given : throw Fail();
                    Write(x => x.FlagBits = (byte)bits);
                }
            );
            t.Real(
                "ObliquingAngle",
                null,
                () => CadUnits.NormalizeAngle(style.ObliquingAngle),
                v =>
                {
                    // Up to 85 degrees either way, or as near a whole turn, as a text's. The library takes the slant about
                    // nought, not the turn: 6.1 is given as -0.18. A value it refused would take the routine's step back.
                    double slant = LispDrawing.WrapObliqueAngle(v);

                    if (Math.Abs(slant) > (85.0 * Math.PI / 180.0) + 1E-12)
                    {
                        throw Fail();
                    }

                    Write(x => x.ObliquingAngle = slant);
                }
            );
            t.Real(
                "PriorSize",
                null,
                () => style.PriorSize,
                v =>
                {
                    // Above nought, as AutoCAD 2021 takes it: nought is refused.
                    Positive(v);
                    Write(x => x.PriorSize = v);
                }
            );
            t.Real(
                "TextSize",
                null,
                () => style.TextSize,
                v =>
                {
                    double size = Size(v);
                    Write(x => x.TextSize = size);
                }
            );
            t.Real(
                "XScale",
                null,
                () => style.XScale,
                v =>
                {
                    // From 0.01 to 100.
                    double scale = v >= 0.01 && v <= 100.0 ? v : throw Fail();
                    Write(x => x.XScale = scale);
                }
            );
            return t;
        }

        private Table LinetypeTable(DxfLinetypeTableRecord linetype)
        {
            Table t = Record(linetype, "AcDbLinetypeTableRecord");
            string name = linetype.Name;

            void Write(Action<DxfLinetypeTableRecord> change) =>
                Edit(() =>
                    Document.ApplyEdit(
                        "LINETYPE",
                        new[]
                        {
                            new CadEditRecord(CadEditRecordKind.TableChanged, null, "Linetype " + name, name, name),
                        },
                        s => change(s.Database.LinetypeTable[name])
                    )
                );

            t.Text("Name", "const ACHAR*", "Name", () => name, v => Edit(() => CadLinetypes.Rename(Document, name, v)));
            t.Text("Comments", "const ACHAR*", null, () => linetype.Comments, v => Write(x => x.Comments = v));
            // The alignment of group 72: 'S' where the linetype is scaled to fit, 'A' otherwise.
            t.Flag(
                "IsScaledToFit",
                null,
                () =>
                    linetype
                        .Item.File.OwnGroupsOf(linetype.Item, 0)
                        .Any(g => g.TypeCode == 72 && g.Value.Trim() == "83"),
                v => Write(x => SetCode(x.Item, 72, v ? 83 : 65))
            );
            // The library writes no count of dashes into a linetype of a drawing.
            t.Add("NumDashes", "int", null, () => linetype.NumDashes);
            t.Real(
                "PatternLength",
                null,
                () => linetype.PatternLength,
                v =>
                {
                    double length = v >= 0.0 ? v : throw Fail();
                    Write(x => x.PatternLength = length);
                }
            );
            return t;
        }

        private static void SetCode(DxfItem item, int code, int value) =>
            item.File.SetValues(
                item,
                new[] { new KeyValuePair<int, string>(code, value.ToString(CultureInfo.InvariantCulture)) },
                new[] { 100, code },
                false
            );

        private Table DimStyleTable(DxfDimStyleTableRecord style)
        {
            Table t = Record(style, "AcDbDimStyleTableRecord");
            string name = style.Name;
            t.Text(
                "Name",
                "const ACHAR*",
                "Name",
                () => name,
                v => Edit(() => CadDimStyleEditor.Rename(Document, name, v))
            );

            // A variable written changes the style's record and leaves the header's variables, as AutoCAD 2021 does.
            Variables(
                t,
                () => style,
                (variable, value) =>
                    Edit(() =>
                        CadDimStyleEditor.Apply(
                            Document,
                            name,
                            new Dictionary<string, object> { [variable.Name] = value },
                            header: false
                        )
                    )
            );
            return t;
        }

        #endregion
    }
}
