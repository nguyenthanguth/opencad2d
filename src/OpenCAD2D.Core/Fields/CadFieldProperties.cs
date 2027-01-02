using System;
using System.Collections.Generic;
using System.Globalization;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>What a property of an object is, which says how its field formats it.</summary>
    internal enum CadFieldKind
    {
        /// <summary>Words.</summary>
        Text,

        /// <summary>A whole number.</summary>
        Whole,

        /// <summary>A length or other real.</summary>
        Real,

        /// <summary>An angle in radians.</summary>
        Angle,

        /// <summary>A point, as its x, y and z.</summary>
        Point,
    }

    /// <summary>A property of an object a field can read, by the name AutoCAD's ActiveX gives it.</summary>
    internal sealed class CadFieldProperty
    {
        private readonly Func<DxfEntity, CadDocument, object> _readWithDocument;

        internal CadFieldProperty(string name, CadFieldKind kind, Func<DxfEntity, object> read)
        {
            Name = name;
            Kind = kind;
            Read = read;
            _readWithDocument = (entity, _) => read(entity);
        }

        internal CadFieldProperty(string name, CadFieldKind kind, Func<DxfEntity, CadDocument, object> read)
        {
            Name = name;
            Kind = kind;
            Read = entity => read(entity, null);
            _readWithDocument = read;
        }

        /// <summary>Gets the name: Area, Layer, Radius.</summary>
        internal string Name { get; }

        /// <summary>Gets what the property is.</summary>
        internal CadFieldKind Kind { get; }

        /// <summary>Reads the property of an object: a string, an int, a double, or a <see cref="GeoPoint3"/>.</summary>
        internal Func<DxfEntity, object> Read { get; }

        /// <summary>Reads the property of an object using the owning drawing when needed (named plot styles, the UCS).</summary>
        internal object ReadValue(DxfEntity entity, CadDocument document) => _readWithDocument(entity, document);
    }

    /// <summary>
    /// The properties of an object a field of the kind Object can show, by their names in AutoCAD's ActiveX: those of every
    /// object (Color, Handle, Layer, Linetype, LinetypeScale, Lineweight, ObjectName) and those of a line (Angle, Delta,
    /// EndPoint, Length, StartPoint), a circle (Area, Center, Circumference, Diameter, Radius), an arc, an ellipse, a polyline
    /// (Area, Closed, ConstantWidth, Elevation, Length), a text, an MTEXT, a block reference, a hatch and a region.
    /// </summary>
    internal static class CadFieldProperties
    {
        private sealed class PropertySet
        {
            internal IReadOnlyList<CadFieldProperty> Ordered { get; }

            internal Dictionary<string, CadFieldProperty> ByName { get; }

            internal PropertySet(params CadFieldProperty[] own)
            {
                var list = new List<CadFieldProperty>(own.Length + CommonProperties.Length);
                list.AddRange(own);
                list.AddRange(CommonProperties);
                list.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
                Ordered = list.AsReadOnly();
                var map = new Dictionary<string, CadFieldProperty>(list.Count, StringComparer.OrdinalIgnoreCase);

                foreach (CadFieldProperty property in list)
                {
                    map[property.Name] = property;
                }

                ByName = map;
            }
        }

        private static readonly CadFieldProperty[] CommonProperties =
        {
            P("Color", CadFieldKind.Text, e => ColorName(e.Color)),
            P("Handle", CadFieldKind.Text, e => e.Handle ?? string.Empty),
            P("Layer", CadFieldKind.Text, e => e.Layer ?? "0"),
            P("Linetype", CadFieldKind.Text, e => string.IsNullOrEmpty(e.Linetype) ? "ByLayer" : e.Linetype),
            P("LinetypeScale", CadFieldKind.Real, e => e.LinetypeScale),
            P("Lineweight", CadFieldKind.Whole, e => (int)e.LineWeight),
            P("ObjectName", CadFieldKind.Text, e => ObjectName(e)),
            P("PlotStyleName", CadFieldKind.Text, (e, document) => PlotStyleName(e, document?.Database)),
            P("Transparency", CadFieldKind.Text, e => CadProperties.TransparencyText(e.Transparency)),
        };

        private static readonly PropertySet CommonSet = new PropertySet();

        private static readonly PropertySet LineSet = new PropertySet(
            P("Angle", CadFieldKind.Angle, e => LineAngle((DxfLine)e)),
            P("Delta", CadFieldKind.Point, e => new GeoPoint3(
                ((DxfLine)e).Delta.X,
                ((DxfLine)e).Delta.Y,
                ((DxfLine)e).Delta.Z
            )),
            P("EndPoint", CadFieldKind.Point, e => ((DxfLine)e).EndPoint),
            P("Length", CadFieldKind.Real, e => ((DxfLine)e).Length),
            P("StartPoint", CadFieldKind.Point, e => ((DxfLine)e).StartPoint)
        );

        private static readonly PropertySet CircleSet = new PropertySet(
            P("Area", CadFieldKind.Real, e => ((DxfCircle)e).Area),
            P("Center", CadFieldKind.Point, e => ((DxfCircle)e).Center),
            P("Circumference", CadFieldKind.Real, e => ((DxfCircle)e).Circumference),
            P("Diameter", CadFieldKind.Real, e => ((DxfCircle)e).Diameter),
            P("Radius", CadFieldKind.Real, e => ((DxfCircle)e).Radius)
        );

        private static readonly PropertySet ArcSet = new PropertySet(
            P("ArcLength", CadFieldKind.Real, e => ((DxfArc)e).Length),
            P("Area", CadFieldKind.Real, e => ((DxfArc)e).Area),
            P("Center", CadFieldKind.Point, e => ((DxfArc)e).Center),
            P("EndAngle", CadFieldKind.Angle, e => ((DxfArc)e).EndAngle),
            P("EndPoint", CadFieldKind.Point, e => ((DxfArc)e).EndPoint),
            P("Radius", CadFieldKind.Real, e => ((DxfArc)e).Radius),
            P("StartAngle", CadFieldKind.Angle, e => ((DxfArc)e).StartAngle),
            P("StartPoint", CadFieldKind.Point, e => ((DxfArc)e).StartPoint),
            P("TotalAngle", CadFieldKind.Angle, e => ((DxfArc)e).TotalAngle)
        );

        private static readonly PropertySet EllipseSet = new PropertySet(
            P("Area", CadFieldKind.Real, e => ((DxfEllipse)e).Area),
            P("Center", CadFieldKind.Point, e => ((DxfEllipse)e).Center),
            P("MajorRadius", CadFieldKind.Real, e => ((DxfEllipse)e).MajorRadius),
            P("MinorRadius", CadFieldKind.Real, e => ((DxfEllipse)e).MinorRadius),
            P("RadiusRatio", CadFieldKind.Real, e => ((DxfEllipse)e).RadiusRatio)
        );

        private static readonly PropertySet PolylineSet = new PropertySet(
            P("Area", CadFieldKind.Real, e => ((DxfPolyline)e).Area),
            P("Closed", CadFieldKind.Whole, e => ((DxfPolyline)e).Closed ? 1 : 0),
            P("ConstantWidth", CadFieldKind.Real, e => ((DxfPolyline)e).ConstantWidth),
            P("Elevation", CadFieldKind.Real, e => ((DxfPolyline)e).Elevation),
            P("Length", CadFieldKind.Real, e => ((DxfPolyline)e).Length)
        );

        private static readonly PropertySet TextSet = new PropertySet(
            P("Height", CadFieldKind.Real, e => ((DxfDBText)e).Height),
            P("InsertionPoint", CadFieldKind.Point, e => ((DxfDBText)e).Position),
            P("Rotation", CadFieldKind.Angle, e => ((DxfDBText)e).Rotation),
            P("StyleName", CadFieldKind.Text, e => ((DxfDBText)e).TextStyleName ?? string.Empty),
            P("TextString", CadFieldKind.Text, e => ((DxfDBText)e).TextString ?? string.Empty),
            P("ScaleFactor", CadFieldKind.Real, e => ((DxfDBText)e).WidthFactor)
        );

        private static readonly PropertySet MTextSet = new PropertySet(
            P("Contents", CadFieldKind.Text, e => ((DxfMText)e).Contents ?? string.Empty),
            P("Height", CadFieldKind.Real, e => ((DxfMText)e).TextHeight),
            P("InsertionPoint", CadFieldKind.Point, e => ((DxfMText)e).Location),
            P("Rotation", CadFieldKind.Angle, e => ((DxfMText)e).Rotation),
            P("StyleName", CadFieldKind.Text, e => ((DxfMText)e).TextStyleName ?? string.Empty),
            P("TextString", CadFieldKind.Text, e => ((DxfMText)e).Contents ?? string.Empty),
            P("Width", CadFieldKind.Real, e => ((DxfMText)e).Width)
        );

        private static readonly PropertySet BlockReferenceSet = new PropertySet(
            P("InsertionPoint", CadFieldKind.Point, e => ((DxfBlockReference)e).Position),
            P("Name", CadFieldKind.Text, e => ((DxfBlockReference)e).Name ?? string.Empty),
            P("Rotation", CadFieldKind.Angle, e => ((DxfBlockReference)e).Rotation),
            P("XScaleFactor", CadFieldKind.Real, e => ((DxfBlockReference)e).ScaleFactors.X),
            P("YScaleFactor", CadFieldKind.Real, e => ((DxfBlockReference)e).ScaleFactors.Y),
            P("ZScaleFactor", CadFieldKind.Real, e => ((DxfBlockReference)e).ScaleFactors.Z)
        );

        private static readonly PropertySet HatchSet = new PropertySet(
            P("Area", CadFieldKind.Real, e => CadHatchBoundaries.MeasureArea((DxfHatch)e)),
            P("PatternAngle", CadFieldKind.Angle, e => ((DxfHatch)e).PatternAngle),
            P("PatternName", CadFieldKind.Text, e => ((DxfHatch)e).PatternName ?? string.Empty),
            P("PatternScale", CadFieldKind.Real, e => ((DxfHatch)e).PatternScale)
        );

        private static readonly PropertySet DimensionSet = new PropertySet(
            P("Measurement", CadFieldKind.Real, e => ((DxfDimension)e).Measurement),
            P("StyleName", CadFieldKind.Text, e => ((DxfDimension)e).DimensionStyleName ?? string.Empty),
            P("TextOverride", CadFieldKind.Text, e => ((DxfDimension)e).DimensionText ?? string.Empty),
            P("TextRotation", CadFieldKind.Angle, e => ((DxfDimension)e).TextRotation)
        );

        private static readonly PropertySet RegionSet = new PropertySet(
            P("Area", CadFieldKind.Real, e => ((DxfUnknownEntity)e).GetRegionShape().Area),
            P("Perimeter", CadFieldKind.Real, e => ((DxfUnknownEntity)e).GetRegionShape().Perimeter),
            // Two numbers in the current UCS; a region off its plane has none, and the field shows ####.
            P("Centroid", CadFieldKind.Point, (e, document) =>
                CadMassProperties.CentroidInUcs(
                    ((DxfUnknownEntity)e).GetRegionShape(),
                    document.Ucs.Current,
                    Tolerance.Default
                ) ?? throw new InvalidOperationException(CadTexts.Get("cmd.field-properties.region-is-not-on-the-ucs"))
            )
        );

        private static readonly PropertySet SplineSet = new PropertySet(
            P("Area", CadFieldKind.Real, e => ((DxfSpline)e).Area),
            P("Closed", CadFieldKind.Whole, e => ((DxfSpline)e).Closed ? 1 : 0),
            P("Degree", CadFieldKind.Whole, e => ((DxfSpline)e).Degree),
            P("FitTolerance", CadFieldKind.Real, e => ((DxfSpline)e).FitTolerance),
            P("IsPeriodic", CadFieldKind.Whole, e => ((DxfSpline)e).IsPeriodic ? 1 : 0),
            P("IsPlanar", CadFieldKind.Whole, e => ((DxfSpline)e).IsPlanar ? 1 : 0),
            P("IsRational", CadFieldKind.Whole, e => ((DxfSpline)e).IsRational ? 1 : 0),
            P("NumberOfControlPoints", CadFieldKind.Whole, e => ((DxfSpline)e).NumControlPoints),
            P("NumberOfFitPoints", CadFieldKind.Whole, e => ((DxfSpline)e).NumFitPoints)
        );

        private static readonly PropertySet ViewportSet = new PropertySet(
            P("Center", CadFieldKind.Point, e => ((DxfViewport)e).CenterPoint),
            P("CustomScale", CadFieldKind.Real, e => ((DxfViewport)e).CustomScale),
            P("DisplayLocked", CadFieldKind.Whole, e => ((DxfViewport)e).Locked ? 1 : 0),
            P("GridOn", CadFieldKind.Whole, e => ((DxfViewport)e).GridOn ? 1 : 0),
            P("Height", CadFieldKind.Real, e => ((DxfViewport)e).Height),
            P("ShadePlot", CadFieldKind.Whole, e => (int)((DxfViewport)e).ShadePlot),
            P("SnapOn", CadFieldKind.Whole, e => ((DxfViewport)e).SnapOn ? 1 : 0),
            P("StandardScale", CadFieldKind.Whole, e => (int)((DxfViewport)e).StandardScale),
            P("StandardScale2", CadFieldKind.Whole, e => (int)((DxfViewport)e).StandardScale),
            P("TwistAngle", CadFieldKind.Angle, e => ((DxfViewport)e).TwistAngle),
            P("ViewportOn", CadFieldKind.Whole, e => ((DxfViewport)e).On ? 1 : 0),
            P("Width", CadFieldKind.Real, e => ((DxfViewport)e).Width)
        );

        private static PropertySet SetFor(DxfEntity entity)
        {
            switch (entity)
            {
                case DxfLine _:
                    return LineSet;
                case DxfCircle _:
                    return CircleSet;
                case DxfArc _:
                    return ArcSet;
                case DxfEllipse _:
                    return EllipseSet;
                case DxfPolyline _:
                    return PolylineSet;
                case DxfDBText _:
                    return TextSet;
                case DxfMText _:
                    return MTextSet;
                case DxfBlockReference _:
                    return BlockReferenceSet;
                case DxfHatch _:
                    return HatchSet;
                case DxfDimension _:
                    return DimensionSet;
                case DxfSpline _:
                    return SplineSet;
                case DxfViewport _:
                    return ViewportSet;
                case DxfUnknownEntity region when region.DxfName == "REGION":
                    return RegionSet;
                default:
                    return CommonSet;
            }
        }

        /// <summary>Gives the properties of an object, by name.</summary>
        /// <param name="entity">The object.</param>
        /// <returns>The properties, those of every object after the object's own, each set in the order of its names.</returns>
        internal static IReadOnlyList<CadFieldProperty> Of(DxfEntity entity) => SetFor(entity).Ordered;

        /// <summary>Finds a property of an object by its name, letters of either case the same; null where it has none.</summary>
        internal static CadFieldProperty Find(DxfEntity entity, string name) =>
            name != null && SetFor(entity).ByName.TryGetValue(name, out CadFieldProperty property) ? property : null;

        /// <summary>The angle of a line as AutoCAD's AcDbLine gives it, from 0 up to but not including 2 pi: a line from (30, 40) to (0, 0) is 4.068888 (233.13 degrees), not -2.214297.</summary>
        private static double LineAngle(DxfLine line)
        {
            double angle = Math.Atan2(line.EndPoint.Y - line.StartPoint.Y, line.EndPoint.X - line.StartPoint.X);

            if (angle < 0.0)
            {
                angle += 2.0 * Math.PI;
            }

            return angle >= 2.0 * Math.PI ? 0.0 : angle;
        }

        private static CadFieldProperty P(string name, CadFieldKind kind, Func<DxfEntity, object> read) =>
            new CadFieldProperty(name, kind, read);

        private static CadFieldProperty P(string name, CadFieldKind kind, Func<DxfEntity, CadDocument, object> read) =>
            new CadFieldProperty(name, kind, read);

        /// <summary>The colour as AutoCAD's field shows it: BYLAYER, BYBLOCK, lowercase red..white for ACI 1..7, the index for 8..255, or the red, green and blue of a true colour.</summary>
        private static string ColorName(DxfColor color)
        {
            if (color == null || color.IsByLayer)
            {
                return "BYLAYER";
            }

            if (color.IsByBlock)
            {
                return "BYBLOCK";
            }

            return color.IsByColor
                ? color.Red.ToString(CultureInfo.InvariantCulture)
                    + ","
                    + color.Green.ToString(CultureInfo.InvariantCulture)
                    + ","
                    + color.Blue.ToString(CultureInfo.InvariantCulture)
                : CadProperties.ColorText(color).ToLowerInvariant();
        }

        private static string PlotStyleName(DxfEntity entity, DxfDatabase database) =>
            database == null || database.PlotStyleMode
                ? "ByColor"
                : CadProperties.EntityPlotStyleText(database, entity);

        /// <summary>The name of the object's class as AutoCAD gives it: AcDbLine, AcDbPolyline, AcDbText.</summary>
        internal static string ObjectName(DxfEntity entity)
        {
            switch (entity)
            {
                case DxfLine _:
                    return "AcDbLine";
                case DxfCircle _:
                    return "AcDbCircle";
                case DxfArc _:
                    return "AcDbArc";
                case DxfEllipse _:
                    return "AcDbEllipse";
                case DxfPolyline _:
                    return "AcDbPolyline";
                case DxfMText _:
                    return "AcDbMText";
                case DxfAttributeReference _:
                    return "AcDbAttribute";
                case DxfAttributeDefinition _:
                    return "AcDbAttributeDefinition";
                case DxfDBText _:
                    return "AcDbText";
                case DxfBlockReference _:
                    return "AcDbBlockReference";
                case DxfHatch _:
                    return "AcDbHatch";
                case DxfSpline _:
                    return "AcDbSpline";
                case DxfViewport _:
                    return "AcDbViewport";
                default:
                    string name = entity is DxfUnknownEntity unknown
                        ? unknown.DxfName
                        : entity.GetType().Name.Replace("Dxf", string.Empty);
                    return "AcDb"
                        + (
                            name.Length == 0
                                ? name
                                : char.ToUpperInvariant(name[0]) + name.Substring(1).ToLowerInvariant()
                        );
            }
        }
    }
}
