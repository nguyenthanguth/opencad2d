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
    }

    /// <summary>What a <c>DrawJig</c> draws with, as AutoCAD's <c>WorldDraw</c>.</summary>
    public abstract class WorldDraw : CommonDraw
    {
        /// <summary>Makes what draws.</summary>
        protected WorldDraw() { }

        /// <summary>Gets what draws shapes.</summary>
        public abstract WorldGeometry Geometry { get; }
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
    }
}
