using System;
using System.Collections.Generic;
using OpenCAD2D.Colors;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;

namespace OpenCAD2D.GraphicsInterface
{
    /// <summary>What draws, as AutoCAD's <c>CommonDraw</c>.</summary>
    public abstract class CommonDraw : RXObject
    {
        private protected CommonDraw() { }

        /// <summary>Gets whether what is drawn is being dragged.</summary>
        public abstract bool IsDragging { get; }

        /// <summary>Gets what draws shapes.</summary>
        public abstract Geometry RawGeometry { get; }

        /// <summary>Gets what the shapes drawn next look like.</summary>
        public abstract SubEntityTraits SubEntityTraits { get; }

        /// <summary>Gets what is known of the drawing being drawn.</summary>
        public abstract Context Context { get; }

        /// <summary>Gets why the drawing is made.</summary>
        public abstract RegenType RegenType { get; }

        /// <summary>Gets whether Esc was pressed, after which nothing more need be drawn.</summary>
        public abstract bool RegenAbort { get; }

        /// <summary>Gets the lines a curved face is shown by, 8 as AutoCAD 2021 gives.</summary>
        public abstract int NumberOfIsolines { get; }

        /// <summary>Gets how far a shape drawn of straight pieces may be from a curve: a fifth of a pixel.</summary>
        /// <param name="deviationType">What is measured.</param>
        /// <param name="pointOnCurve">A point of the curve.</param>
        /// <returns>The distance, in drawing units.</returns>
        public abstract double Deviation(DeviationType deviationType, Point3d pointOnCurve);
    }

    /// <summary>What a <c>DrawJig</c> draws with, as AutoCAD's <c>WorldDraw</c>.</summary>
    public abstract class WorldDraw : CommonDraw
    {
        /// <summary>Makes what draws.</summary>
        protected WorldDraw() { }

        /// <summary>Gets what draws shapes.</summary>
        public abstract WorldGeometry Geometry { get; }
    }

    /// <summary>What draws by the view looked at, as AutoCAD's <c>ViewportDraw</c>.</summary>
    public abstract class ViewportDraw : CommonDraw
    {
        /// <summary>Makes what draws.</summary>
        protected ViewportDraw() { }

        /// <summary>Gets what draws shapes.</summary>
        public abstract ViewportGeometry Geometry { get; }

        /// <summary>Gets the view looked at.</summary>
        public abstract Viewport Viewport { get; }

        /// <summary>Gets the id of the viewport; none in model space.</summary>
        public abstract ObjectId ViewportObjectId { get; }

        /// <summary>Gets the number of the drawing pass; 0.</summary>
        public abstract int SequenceNumber { get; }
    }

    /// <summary>The shapes drawn, as AutoCAD's <c>Geometry</c>. Points are world coordinates.</summary>
    public abstract class Geometry : RXObject
    {
        private protected Geometry() { }

        /// <summary>Gets the transformation the shapes are drawn under.</summary>
        public abstract Matrix3d ModelToWorldTransform { get; }

        /// <summary>Gets the inverse of <see cref="ModelToWorldTransform"/>.</summary>
        public abstract Matrix3d WorldToModelTransform { get; }

        /// <summary>Draws an entity; another kind of object is not drawn.</summary>
        /// <param name="value">What to draw.</param>
        /// <returns>False.</returns>
        public abstract bool Draw(Drawable value);

        /// <summary>Draws a circle.</summary>
        /// <param name="center">The middle.</param>
        /// <param name="radius">The radius.</param>
        /// <param name="normal">The normal of its plane.</param>
        /// <returns>False.</returns>
        public abstract bool Circle(Point3d center, double radius, Vector3d normal);

        /// <summary>Draws the circle through three points.</summary>
        /// <param name="firstPoint">A point.</param>
        /// <param name="secondPoint">A point.</param>
        /// <param name="thirdPoint">A point.</param>
        /// <returns>False.</returns>
        public abstract bool Circle(Point3d firstPoint, Point3d secondPoint, Point3d thirdPoint);

        /// <summary>Draws an arc.</summary>
        /// <param name="center">The middle.</param>
        /// <param name="radius">The radius.</param>
        /// <param name="normal">The normal of its plane.</param>
        /// <param name="startVector">The way to its start.</param>
        /// <param name="sweepAngle">How far it turns, in radians, counter-clockwise about the normal.</param>
        /// <param name="arcType">Alone, with the chord, or with the radii.</param>
        /// <returns>False.</returns>
        public abstract bool CircularArc(
            Point3d center,
            double radius,
            Vector3d normal,
            Vector3d startVector,
            double sweepAngle,
            ArcType arcType
        );

        /// <summary>Draws the arc through three points.</summary>
        /// <param name="start">Its start.</param>
        /// <param name="point">A point of it.</param>
        /// <param name="endingPoint">Its end.</param>
        /// <param name="arcType">Alone, with the chord, or with the radii.</param>
        /// <returns>False.</returns>
        public abstract bool CircularArc(Point3d start, Point3d point, Point3d endingPoint, ArcType arcType);

        /// <summary>Draws a closed outline.</summary>
        /// <param name="points">Its corners.</param>
        /// <returns>False.</returns>
        public abstract bool Polygon(Point3dCollection points);

        /// <summary>Draws straight segments from each point to the next.</summary>
        /// <param name="points">The points.</param>
        /// <param name="normal">The normal of their plane.</param>
        /// <param name="subEntityMarker">Not used.</param>
        /// <returns>False.</returns>
        public abstract bool Polyline(Point3dCollection points, Vector3d normal, IntPtr subEntityMarker);

        /// <summary>Draws some segments of a polyline.</summary>
        /// <param name="value">The polyline.</param>
        /// <param name="fromIndex">The first vertex.</param>
        /// <param name="segments">How many segments.</param>
        /// <returns>False.</returns>
        public abstract bool Polyline(DatabaseServices.Polyline value, int fromIndex, int segments);

        /// <summary>Draws a line of text.</summary>
        /// <param name="position">Where it starts.</param>
        /// <param name="normal">The normal of its plane.</param>
        /// <param name="direction">The way it runs.</param>
        /// <param name="height">The height of the letters.</param>
        /// <param name="width">The width factor.</param>
        /// <param name="oblique">The slant, in radians.</param>
        /// <param name="message">The words.</param>
        /// <returns>False.</returns>
        public abstract bool Text(
            Point3d position,
            Vector3d normal,
            Vector3d direction,
            double height,
            double width,
            double oblique,
            string message
        );

        /// <summary>Draws a straight line.</summary>
        /// <param name="startPoint">One end.</param>
        /// <param name="endPoint">The other.</param>
        /// <returns>False.</returns>
        public abstract bool WorldLine(Point3d startPoint, Point3d endPoint);

        /// <summary>Draws part of an ellipse.</summary>
        /// <param name="center">The middle.</param>
        /// <param name="normal">The normal of its plane.</param>
        /// <param name="majorAxisLength">Half its long axis.</param>
        /// <param name="minorAxisLength">Half its short axis.</param>
        /// <param name="startDegreeInRads">The angle from the long axis to its start, in radians.</param>
        /// <param name="endDegreeInRads">The angle to its end.</param>
        /// <param name="tiltDegreeInRads">The angle the long axis is turned by.</param>
        /// <param name="arcType">Alone, with the chord, or with the radii.</param>
        /// <returns>False.</returns>
        public abstract bool EllipticalArc(
            Point3d center,
            Vector3d normal,
            double majorAxisLength,
            double minorAxisLength,
            double startDegreeInRads,
            double endDegreeInRads,
            double tiltDegreeInRads,
            ArcType arcType
        );

        /// <summary>Draws a line with no end from the first point through the second.</summary>
        /// <param name="point1">Where it starts.</param>
        /// <param name="point2">A point it goes through.</param>
        /// <returns>False.</returns>
        public abstract bool Ray(Point3d point1, Point3d point2);

        /// <summary>Draws the line through two points, with no end either way.</summary>
        /// <param name="point1">A point.</param>
        /// <param name="point2">Another.</param>
        /// <returns>False.</returns>
        public abstract bool Xline(Point3d point1, Point3d point2);

        /// <summary>Draws dots in a row.</summary>
        /// <param name="count">How many.</param>
        /// <param name="start">The first.</param>
        /// <param name="step">From one to the next.</param>
        /// <returns>False.</returns>
        public abstract bool RowOfDots(int count, Point3d start, Vector3d step);

        /// <summary>Draws dots.</summary>
        /// <param name="points">Where.</param>
        /// <param name="normals">Not used.</param>
        /// <param name="subentityMarkers">Not used.</param>
        /// <returns>False.</returns>
        public abstract bool Polypoint(
            Point3dCollection points,
            Vector3dCollection normals,
            IntPtrCollection subentityMarkers
        );

        /// <summary>
        /// Draws words in a text style. Where <paramref name="raw"/> is false, <c>%%d</c> and the like are read; else they
        /// stand as written.
        /// </summary>
        /// <param name="position">Where the words start.</param>
        /// <param name="normal">The normal of their plane.</param>
        /// <param name="direction">The way they run.</param>
        /// <param name="message">The words.</param>
        /// <param name="raw">Whether the words are drawn as written.</param>
        /// <param name="textStyle">Their height, width, slant and style.</param>
        /// <returns>False.</returns>
        public abstract bool Text(
            Point3d position,
            Vector3d normal,
            Vector3d direction,
            string message,
            bool raw,
            TextStyle textStyle
        );

        /// <summary>Draws a picture of plain pixels on the parallelogram of a corner and two sides.</summary>
        /// <param name="imageSource">The pixels.</param>
        /// <param name="position">The corner of the lower left pixel.</param>
        /// <param name="u">The side along the width.</param>
        /// <param name="v">The side up the height.</param>
        /// <returns>False.</returns>
        public abstract bool Image(ImageBGRA32 imageSource, Point3d position, Vector3d u, Vector3d v);

        /// <summary>Draws a picture, its alpha read as asked.</summary>
        /// <param name="imageSource">The pixels.</param>
        /// <param name="position">The corner of the lower left pixel.</param>
        /// <param name="u">The side along the width.</param>
        /// <param name="v">The side up the height.</param>
        /// <param name="transparencyMode">How alpha is read: not at all, clear or not, or as it is.</param>
        /// <returns>False.</returns>
        public abstract bool Image(
            ImageBGRA32 imageSource,
            Point3d position,
            Vector3d u,
            Vector3d v,
            TransparencyMode transparencyMode
        );

        /// <summary>Clips what is drawn next to a ring, within the rings pushed before.</summary>
        /// <param name="boundary">The ring.</param>
        /// <returns>True.</returns>
        public abstract bool PushClipBoundary(ClipBoundary boundary);

        /// <summary>Ends the clip pushed last.</summary>
        public abstract void PopClipBoundary();

        /// <summary>Draws what follows in the plane of a normal, after the transformations pushed before.</summary>
        /// <param name="normal">The normal.</param>
        /// <returns>True.</returns>
        public abstract bool PushModelTransform(Vector3d normal);

        /// <summary>Draws what follows under a transformation, after those pushed before.</summary>
        /// <param name="matrix">The transformation.</param>
        /// <returns>True.</returns>
        public abstract bool PushModelTransform(Matrix3d matrix);

        /// <summary>Takes back the last transformation pushed.</summary>
        /// <returns>False where none is left.</returns>
        public abstract bool PopModelTransform();
    }

    /// <summary>The shapes of a <see cref="WorldDraw"/>, as AutoCAD's <c>WorldGeometry</c>.</summary>
    public abstract class WorldGeometry : Geometry
    {
        /// <summary>Makes what draws.</summary>
        protected WorldGeometry() { }

        /// <summary>
        /// Says what box the drawing fills, which AutoCAD uses where it cannot tell; here what is drawn is measured, and the
        /// object's extents stay its own.
        /// </summary>
        /// <param name="extents">The box.</param>
        public abstract void SetExtents(Extents3d extents);

        /// <summary>Says that the attributes of a block follow; nothing is told apart here.</summary>
        public abstract void StartAttributesSegment();
    }

    /// <summary>The shapes of a <see cref="ViewportDraw"/>, as AutoCAD's <c>ViewportGeometry</c>.</summary>
    public abstract class ViewportGeometry : Geometry
    {
        /// <summary>Makes what draws.</summary>
        protected ViewportGeometry() { }

        /// <summary>Draws straight segments given in the eye's coordinates, those of the world in a plan view.</summary>
        /// <param name="points">The points.</param>
        /// <returns>False.</returns>
        public abstract bool PolylineEye(Point3dCollection points);

        /// <summary>Draws a closed outline given in the eye's coordinates.</summary>
        /// <param name="points">Its corners.</param>
        /// <returns>False.</returns>
        public abstract bool PolygonEye(Point3dCollection points);

        /// <summary>Draws straight segments given in pixels of the screen, from the lower left corner of the view.</summary>
        /// <param name="points">The points.</param>
        /// <returns>False.</returns>
        public abstract bool DeviceContextPolyline(Point3dCollection points);

        /// <summary>Draws a closed outline given in pixels of the screen.</summary>
        /// <param name="points">Its corners.</param>
        /// <returns>False.</returns>
        public abstract bool DeviceContextPolygon(Point3dCollection points);
    }

    /// <summary>What the shapes drawn next look like, as AutoCAD's <c>SubEntityTraits</c>.</summary>
    public abstract class SubEntityTraits : RXObject
    {
        /// <summary>Makes the traits.</summary>
        protected SubEntityTraits() { }

        /// <summary>Gets or sets the colour number; 256, by layer, until set.</summary>
        public abstract short Color { get; set; }

        /// <summary>Gets or sets the colour.</summary>
        public abstract EntityColor TrueColor { get; set; }

        /// <summary>Gets or sets the layer; no id until set, the current layer then.</summary>
        public abstract ObjectId Layer { get; set; }

        /// <summary>Gets or sets the linetype; no id until set.</summary>
        public abstract ObjectId LineType { get; set; }

        /// <summary>Gets or sets the scale of the linetype.</summary>
        public abstract double LineTypeScale { get; set; }

        /// <summary>Gets or sets the lineweight.</summary>
        public abstract LineWeight LineWeight { get; set; }

        /// <summary>Gets or sets the transparency.</summary>
        public abstract Transparency Transparency { get; set; }

        /// <summary>Gets or sets whether closed shapes are filled; FillNever until set.</summary>
        public abstract FillType FillType { get; set; }
    }

    /// <summary>The look of a whole object, given to what sets its attributes, as AutoCAD's <c>DrawableTraits</c>.</summary>
    public abstract partial class DrawableTraits : SubEntityTraits
    {
        /// <summary>Makes the traits.</summary>
        protected DrawableTraits() { }

        /// <summary>Takes the look of an entity: its colour, layer, linetype and its scale, lineweight and transparency.</summary>
        /// <param name="entity">The entity.</param>
        public virtual void SetupForEntity(Entity entity)
        {
            System.ArgumentNullException.ThrowIfNull(entity);
            TrueColor = entity.Color.EntityColor;
            Color = (short)entity.ColorIndex;
            Layer = entity.LayerId;
            LineType = entity.LinetypeId;
            LineTypeScale = entity.LinetypeScale;
            LineWeight = entity.LineWeight;
            Transparency = entity.Transparency;
        }
    }

    /// <summary>What is known of the drawing being drawn, as AutoCAD's <c>Context</c>.</summary>
    public abstract class Context : RXObject
    {
        /// <summary>Makes the context.</summary>
        protected Context() { }

        /// <summary>Gets the drawing.</summary>
        public abstract Database Database { get; }

        /// <summary>Gets whether a plot is being made.</summary>
        public abstract bool IsPlotGeneration { get; }

        /// <summary>Gets whether PostScript is being written; false.</summary>
        public abstract bool IsPostScriptOut { get; }

        /// <summary>Gets whether what is drawn is clipped.</summary>
        public abstract bool IsBoundaryClipping { get; }

        /// <summary>Gets whether what is drawn stands in a block.</summary>
        public virtual bool IsNesting => false;

        /// <summary>Gets the lineweight of what is drawn by block; the default.</summary>
        public virtual LineWeight ByBlockLineWeight => LineWeight.ByLineWeightDefault;

        /// <summary>Gets the colour of what is drawn by block.</summary>
        public virtual EntityColor EffectiveColor => EntityColor.FromIndex(256);

        /// <summary>Gets whether TrueType words are drawn by their outlines; true.</summary>
        public virtual bool SupportsTrueTypeText => true;
    }

    /// <summary>The view looked at, as AutoCAD's <c>Viewport</c>: a plan view, whose eye's coordinates are the world's.</summary>
    public abstract class Viewport : RXObject
    {
        /// <summary>Makes the view.</summary>
        protected Viewport() { }

        /// <summary>Gets the number of the window; 2, as in model space.</summary>
        public abstract int AcadWindowId { get; }

        /// <summary>Gets whether the view is in perspective; false.</summary>
        public abstract bool IsPerspective { get; }

        /// <summary>Gets the point looked at: the middle of the view.</summary>
        public abstract Point3d CameraTarget { get; }

        /// <summary>Gets the point looked from, one above <see cref="CameraTarget"/>.</summary>
        public abstract Point3d CameraLocation { get; }

        /// <summary>Gets the way that is up on the screen.</summary>
        public abstract Vector3d CameraUpVector { get; }

        /// <summary>Gets the way towards the eye.</summary>
        public virtual Vector3d ViewDirection => Vector3d.ZAxis;

        /// <summary>Gets the corners of the view in pixels.</summary>
        public abstract Extents2d DeviceContextViewportCorners { get; }

        /// <summary>Gives the pixels of a square of one drawing unit at a point.</summary>
        /// <param name="givenWorldPoint">The point.</param>
        /// <returns>The pixels across and up.</returns>
        public abstract Point2d GetNumPixelsInUnitSquare(Point3d givenWorldPoint);

        /// <summary>Gets the factor of linetype scale of the view; 1.</summary>
        public abstract double LinetypeScaleMultiplier { get; }

        /// <summary>Gets the length under which a pattern's dashes are not seen.</summary>
        public abstract double LinetypeGenerationCriteria { get; }

        /// <summary>Gets the transformation from the world to the eye.</summary>
        public abstract Matrix3d WorldToEyeTransform { get; }

        /// <summary>Gets the transformation from the eye to the world.</summary>
        public abstract Matrix3d EyeToWorldTransform { get; }

        /// <summary>Gets the transformation from the object's coordinates to the eye.</summary>
        public abstract Matrix3d ModelToEyeTransform { get; }

        /// <summary>Gets the transformation from the eye to the object's coordinates.</summary>
        public abstract Matrix3d EyeToModelTransform { get; }

        /// <summary>Gives a point as the perspective shows it; the point itself in a plan view.</summary>
        /// <param name="value">The point.</param>
        /// <returns>The point.</returns>
        public abstract Point3d DoPerspective(Point3d value);

        /// <summary>Gives the point the perspective shows at a point; the point itself in a plan view.</summary>
        /// <param name="value">The point.</param>
        /// <returns>The point.</returns>
        public abstract Point3d DoInversePerspective(Point3d value);

        /// <summary>Gets whether a layer is shown in the view.</summary>
        /// <param name="idLayer">The layer.</param>
        /// <returns>False where it is off or frozen.</returns>
        public virtual bool LayerVisible(ObjectId idLayer) =>
            !idLayer.IsNull
            && idLayer.Database.Find(idLayer.Number) is GeometryHelper.Dxf.DxfLayerTableRecord layer
            && !layer.IsOff
            && !layer.IsFrozen;
    }
}
