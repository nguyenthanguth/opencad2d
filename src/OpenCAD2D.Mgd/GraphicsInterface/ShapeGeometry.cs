using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;

namespace OpenCAD2D.GraphicsInterface
{
    // The shapes of a tool made into entities of no drawing, which the display draws as any others.
    internal sealed class ShapeGeometry : WorldGeometry
    {
        private const int Corners = 96;

        private readonly ShapePicture _picture;
        private readonly ShapeTraits _traits;
        private readonly ShapeContext _context;
        private readonly Stack<Matrix3d> _pushed = new();
        private readonly Stack<IReadOnlyList<GeoPoint2[]>> _clipped = new();
        private int _shapes;

        internal ShapeGeometry(ShapePicture picture, ShapeTraits traits, ShapeContext context)
        {
            _picture = picture;
            _traits = traits;
            _context = context;
        }

        // Whether Esc was pressed, after which nothing more is drawn.
        internal bool Aborted { get; private set; }

        public override Matrix3d ModelToWorldTransform => _pushed.Count > 0 ? _pushed.Peek() : Matrix3d.Identity;

        public override Matrix3d WorldToModelTransform => ModelToWorldTransform.Inverse();

        public override bool PushModelTransform(Matrix3d matrix)
        {
            _pushed.Push(ModelToWorldTransform * matrix);
            return true;
        }

        public override bool PushModelTransform(Vector3d normal) => PushModelTransform(Matrix3d.PlaneToWorld(normal));

        public override bool PopModelTransform() => _pushed.TryPop(out _);

        public override bool PushClipBoundary(ClipBoundary boundary)
        {
            ArgumentNullException.ThrowIfNull(boundary);
            Point2dCollection given = boundary.GetAptPoints();
            var ring = new List<Point2d>();

            if (given.Count == 2)
            {
                Point2d a = given[0];
                Point2d b = given[1];
                ring.AddRange(new[] { a, new Point2d(b.X, a.Y), b, new Point2d(a.X, b.Y) });
            }
            else
            {
                foreach (Point2d point in given)
                {
                    ring.Add(point);
                }
            }

            _clipped.Push(_picture.Clips);

            if (ring.Count > 2)
            {
                Matrix3d placed = ModelToWorldTransform * boundary.TransformToClipSpace.Inverse();
                GeoPoint2[] points = ring.Select(p => Flat(new Point3d(p.X, p.Y, 0.0).TransformBy(placed))).ToArray();
                _picture.Clips = _picture.Clips.Append(points).ToArray();
            }

            return true;
        }

        public override void PopClipBoundary()
        {
            if (_clipped.TryPop(out IReadOnlyList<GeoPoint2[]> before))
            {
                _picture.Clips = before;
            }
        }

        public override void SetExtents(Extents3d extents) { }

        public override void StartAttributesSegment() { }

        public override bool Draw(Drawable value)
        {
            ArgumentNullException.ThrowIfNull(value);
            Tick();

            if (value is Entity entity)
            {
                if (_picture.Target != null && ReferenceEquals(entity.Dxf, _picture.Target))
                {
                    Own(entity);
                }
                else
                {
                    _picture.Add(entity, ModelToWorldTransform);
                }
            }
            else
            {
                Hosting.OverruleDraw.Draws(value.GetType(), () =>
                {
                    if (!value.WorldDraw(new ShapeWorldDraw(_picture, _traits, _context)))
                    {
                        value.ViewportDraw(new ShapeViewportDraw(_picture, _traits, _context));
                    }
                });
            }

            return true;
        }

        // The object overruled draws itself, in the look set since it was taken.
        private void Own(Entity entity)
        {
            var own = (DxfEntity)entity.Dxf;

            if (_traits.Changed)
            {
                own = (DxfEntity)own.Clone();
                _traits.Dress(own, false);
            }

            _picture.Own(own, ModelToWorldTransform);
        }

        // Esc is asked for now and then: a tool that draws without end is stopped there.
        private void Tick()
        {
            if ((++_shapes & 255) != 0 && !Aborted)
            {
                return;
            }

            Aborted |= CadDrawOverrules.EscapeAsked?.Invoke() == true;

            if (Aborted)
            {
                throw new OperationCanceledException("Esc was pressed.");
            }
        }

        private bool Put(Entity made) => Put(made, ModelToWorldTransform);

        private bool Put(Entity made, Matrix3d under)
        {
            Tick();

            using (made)
            {
                var undo = new List<Action>();

                foreach (DxfEntity part in made.Shown(_picture.Drawing, undo))
                {
                    _traits.Dress(part, true);
                    _picture.Place(part, under);
                }
            }

            return false;
        }

        // A ring filled, in the look of the shapes drawn next; its points under the transformation.
        private bool Fill(IEnumerable<Point3d> points)
        {
            Tick();
            var ring = new List<double>();
            Matrix3d under = ModelToWorldTransform;

            foreach (Point3d point in points)
            {
                Point3d placed = point.TransformBy(under);
                ring.Add(placed.X);
                ring.Add(placed.Y);
            }

            if (ring.Count >= 6)
            {
                _picture.Fill(ring.ToArray(), Look());
            }

            return false;
        }

        // An entity that has the look of the shapes drawn next, for a fill and a picture.
        private DxfEntity Look()
        {
            using var line = new Line();
            DxfEntity look = line.Shown(_picture.Drawing, new List<Action>()).First();
            _traits.Dress(look, true);
            return look;
        }

        private static GeoPoint2 Flat(Point3d p) => new(p.X, p.Y);

        public override bool WorldLine(Point3d startPoint, Point3d endPoint) => Put(new Line(startPoint, endPoint));

        public override bool Circle(Point3d center, double radius, Vector3d normal)
        {
            if (_traits.FillType == FillType.FillAlways)
            {
                using var round = new Circle(center, normal, radius);
                return Fill(
                    Enumerable
                        .Range(0, Corners)
                        .Select(i => round.GetPointAtParameter(2.0 * Math.PI * i / Corners))
                        .ToArray()
                );
            }

            return Put(new Circle(center, normal, radius));
        }

        public override bool Circle(Point3d firstPoint, Point3d secondPoint, Point3d thirdPoint)
        {
            var round = new CircularArc3d(firstPoint, secondPoint, thirdPoint);
            return Circle(round.Center, round.Radius, round.Normal);
        }

        public override bool CircularArc(
            Point3d center,
            double radius,
            Vector3d normal,
            Vector3d startVector,
            double sweepAngle,
            ArcType arcType
        )
        {
            // The arc's angles are read in the plane of its normal.
            Vector3d start = startVector.TransformBy(Matrix3d.WorldToPlane(normal));
            double from = Math.Atan2(start.Y, start.X);
            double to = from + sweepAngle;

            if (sweepAngle < 0.0)
            {
                (from, to) = (to, from);
            }

            var arc = new Arc(center, normal, radius, from, to);
            Point3d first = arc.StartPoint;
            Point3d last = arc.EndPoint;
            Put(arc);
            Close(center, first, last, arcType);
            return false;
        }

        // The chord or the radii of an arc drawn with them.
        private void Close(Point3d center, Point3d first, Point3d last, ArcType arcType)
        {
            if (arcType == ArcType.ArcChord)
            {
                WorldLine(first, last);
            }
            else if (arcType == ArcType.ArcSector)
            {
                WorldLine(center, first);
                WorldLine(center, last);
            }
        }

        public override bool CircularArc(Point3d start, Point3d point, Point3d endingPoint, ArcType arcType)
        {
            var round = new CircularArc3d(start, point, endingPoint);
            Vector3d first = start - round.Center;
            Matrix3d plane = Matrix3d.WorldToPlane(round.Normal);
            Vector3d a = first.TransformBy(plane);
            Vector3d b = (endingPoint - round.Center).TransformBy(plane);
            double sweep = Math.Atan2(b.Y, b.X) - Math.Atan2(a.Y, a.X);

            // Counter-clockwise about the normal of the three points, from the start to the end.
            if (sweep <= 0.0)
            {
                sweep += 2.0 * Math.PI;
            }

            return CircularArc(round.Center, round.Radius, round.Normal, first, sweep, arcType);
        }

        public override bool EllipticalArc(
            Point3d center,
            Vector3d normal,
            double majorAxisLength,
            double minorAxisLength,
            double startDegreeInRads,
            double endDegreeInRads,
            double tiltDegreeInRads,
            ArcType arcType
        )
        {
            double major = majorAxisLength;
            double minor = minorAxisLength;
            double from = startDegreeInRads;
            double to = endDegreeInRads;
            double tilt = tiltDegreeInRads;

            // The long axis of an Ellipse is the longer.
            if (minor > major)
            {
                (major, minor) = (minor, major);
                tilt += Math.PI / 2.0;
                from -= Math.PI / 2.0;
                to -= Math.PI / 2.0;
            }

            if (!(minor > 0.0))
            {
                return false;
            }

            Vector3d axis = new Vector3d(major * Math.Cos(tilt), major * Math.Sin(tilt), 0.0).TransformBy(
                Matrix3d.PlaneToWorld(normal)
            );
            var ellipse = new Ellipse(center, normal, axis, minor / major, from, to);
            Point3d first = ellipse.StartPoint;
            Point3d last = ellipse.EndPoint;
            Put(ellipse);
            Close(center, first, last, arcType);
            return false;
        }

        public override bool Ray(Point3d point1, Point3d point2)
        {
            if (point1 == point2)
            {
                return false;
            }

            return Put(new Ray { BasePoint = point1, UnitDir = (point2 - point1).GetNormal() });
        }

        public override bool Xline(Point3d point1, Point3d point2)
        {
            if (point1 == point2)
            {
                return false;
            }

            return Put(new Xline { BasePoint = point1, UnitDir = (point2 - point1).GetNormal() });
        }

        public override bool RowOfDots(int count, Point3d start, Vector3d step)
        {
            for (int i = 0; i < count; i++)
            {
                Dot(start + (step * i));
            }

            return false;
        }

        public override bool Polypoint(
            Point3dCollection points,
            Vector3dCollection normals,
            IntPtrCollection subentityMarkers
        )
        {
            ArgumentNullException.ThrowIfNull(points);

            foreach (Point3d point in points)
            {
                Dot(point);
            }

            return false;
        }

        // A line of no length, which is drawn as one pixel.
        private void Dot(Point3d at) => Put(new Line(at, at));

        public override bool Polyline(Point3dCollection points, Vector3d normal, IntPtr subEntityMarker) =>
            Segments(points, false);

        public override bool Polygon(Point3dCollection points)
        {
            ArgumentNullException.ThrowIfNull(points);
            return _traits.FillType == FillType.FillAlways ? Fill(points.Cast<Point3d>()) : Segments(points, true);
        }

        private bool Segments(Point3dCollection points, bool closed)
        {
            ArgumentNullException.ThrowIfNull(points);

            for (int i = 1; i < points.Count; i++)
            {
                WorldLine(points[i - 1], points[i]);
            }

            if (closed && points.Count > 2)
            {
                WorldLine(points[points.Count - 1], points[0]);
            }

            return false;
        }

        public override bool Polyline(DatabaseServices.Polyline value, int fromIndex, int segments)
        {
            ArgumentNullException.ThrowIfNull(value);
            int count = value.NumberOfVertices;
            int of = value.Closed ? count : count - 1;

            if (fromIndex <= 0 && segments >= of)
            {
                Draw(value);
                return false;
            }

            var part = new DatabaseServices.Polyline();

            for (int i = 0; i <= segments && i <= of - fromIndex; i++)
            {
                int at = (fromIndex + i) % count;
                bool drawn = i < segments;
                part.AddVertexAt(
                    i,
                    value.GetPoint2dAt(at),
                    drawn ? value.GetBulgeAt(at) : 0.0,
                    drawn ? value.GetStartWidthAt(at) : 0.0,
                    drawn ? value.GetEndWidthAt(at) : 0.0
                );
            }

            part.Elevation = value.Elevation;
            part.Normal = value.Normal;
            return Put(part);
        }

        public override bool Text(
            Point3d position,
            Vector3d normal,
            Vector3d direction,
            double height,
            double width,
            double oblique,
            string message
        )
        {
            DBText text = Words(position, normal, direction);
            text.Height = height;
            text.WidthFactor = width;
            text.Oblique = oblique;
            text.TextString = message ?? string.Empty;
            return Put(text);
        }

        public override bool Text(
            Point3d position,
            Vector3d normal,
            Vector3d direction,
            string message,
            bool raw,
            TextStyle textStyle
        )
        {
            ArgumentNullException.ThrowIfNull(textStyle);
            DBText text = Words(position, normal, direction);
            textStyle.Dress(text, _context.Database, message, raw);
            return Put(text);
        }

        private static DBText Words(Point3d position, Vector3d normal, Vector3d direction)
        {
            var text = new DBText { Normal = normal, Position = position };
            Vector3d way = direction.TransformBy(Matrix3d.WorldToPlane(normal));
            text.Rotation = Math.Atan2(way.Y, way.X);
            return text;
        }

        public override bool Image(ImageBGRA32 imageSource, Point3d position, Vector3d u, Vector3d v) =>
            Image(imageSource, position, u, v, TransparencyMode.Transparency8Bit);

        public override bool Image(
            ImageBGRA32 imageSource,
            Point3d position,
            Vector3d u,
            Vector3d v,
            TransparencyMode transparencyMode
        )
        {
            ArgumentNullException.ThrowIfNull(imageSource);
            Tick();

            if (imageSource.ToPng(transparencyMode) is (byte[] png, string key))
            {
                Matrix3d under = ModelToWorldTransform;
                Point3d corner = position.TransformBy(under);
                Vector3d along = u.TransformBy(under);
                Vector3d up = v.TransformBy(under);
                _picture.Picture(png, key, new[] { corner.X, corner.Y, along.X, along.Y, up.X, up.Y }, Look());
            }

            return false;
        }
    }

    // The shapes of a ViewportDraw: those of the world, and some given in the eye's coordinates or in pixels.
    internal sealed class ShapeViewportGeometry : ViewportGeometry
    {
        private readonly ShapeContext _context;

        internal ShapeViewportGeometry(ShapeGeometry inner, ShapeContext context)
        {
            Inner = inner;
            _context = context;
        }

        internal ShapeGeometry Inner { get; }

        public override bool PolylineEye(Point3dCollection points) =>
            Inner.Polyline(points, Vector3d.ZAxis, IntPtr.Zero);

        public override bool PolygonEye(Point3dCollection points) => Inner.Polygon(points);

        public override bool DeviceContextPolyline(Point3dCollection points) => PolylineEye(Pixels(points));

        public override bool DeviceContextPolygon(Point3dCollection points) => Inner.Polygon(Pixels(points));

        // Pixels from the lower left corner of the view as points of the world.
        private Point3dCollection Pixels(Point3dCollection points)
        {
            ArgumentNullException.ThrowIfNull(points);
            var world = new Point3dCollection();
            CadView view = _context.View;

            foreach (Point3d point in points)
            {
                double x = point.X;
                double y = point.Y;
                view?.ScreenToDrawing(point.X, view.Height - point.Y, out x, out y);
                world.Add(new Point3d(x, y, 0.0));
            }

            return world;
        }

        public override Matrix3d ModelToWorldTransform => Inner.ModelToWorldTransform;

        public override Matrix3d WorldToModelTransform => Inner.WorldToModelTransform;

        public override bool Draw(Drawable value) => Inner.Draw(value);

        public override bool Circle(Point3d center, double radius, Vector3d normal) =>
            Inner.Circle(center, radius, normal);

        public override bool Circle(Point3d firstPoint, Point3d secondPoint, Point3d thirdPoint) =>
            Inner.Circle(firstPoint, secondPoint, thirdPoint);

        public override bool CircularArc(
            Point3d center,
            double radius,
            Vector3d normal,
            Vector3d startVector,
            double sweepAngle,
            ArcType arcType
        ) => Inner.CircularArc(center, radius, normal, startVector, sweepAngle, arcType);

        public override bool CircularArc(Point3d start, Point3d point, Point3d endingPoint, ArcType arcType) =>
            Inner.CircularArc(start, point, endingPoint, arcType);

        public override bool EllipticalArc(
            Point3d center,
            Vector3d normal,
            double majorAxisLength,
            double minorAxisLength,
            double startDegreeInRads,
            double endDegreeInRads,
            double tiltDegreeInRads,
            ArcType arcType
        ) =>
            Inner.EllipticalArc(
                center,
                normal,
                majorAxisLength,
                minorAxisLength,
                startDegreeInRads,
                endDegreeInRads,
                tiltDegreeInRads,
                arcType
            );

        public override bool Polygon(Point3dCollection points) => Inner.Polygon(points);

        public override bool Polyline(Point3dCollection points, Vector3d normal, IntPtr subEntityMarker) =>
            Inner.Polyline(points, normal, subEntityMarker);

        public override bool Polyline(DatabaseServices.Polyline value, int fromIndex, int segments) =>
            Inner.Polyline(value, fromIndex, segments);

        public override bool Polypoint(
            Point3dCollection points,
            Vector3dCollection normals,
            IntPtrCollection subentityMarkers
        ) => Inner.Polypoint(points, normals, subentityMarkers);

        public override bool RowOfDots(int count, Point3d start, Vector3d step) => Inner.RowOfDots(count, start, step);

        public override bool Ray(Point3d point1, Point3d point2) => Inner.Ray(point1, point2);

        public override bool Xline(Point3d point1, Point3d point2) => Inner.Xline(point1, point2);

        public override bool Text(
            Point3d position,
            Vector3d normal,
            Vector3d direction,
            double height,
            double width,
            double oblique,
            string message
        ) => Inner.Text(position, normal, direction, height, width, oblique, message);

        public override bool Text(
            Point3d position,
            Vector3d normal,
            Vector3d direction,
            string message,
            bool raw,
            TextStyle textStyle
        ) => Inner.Text(position, normal, direction, message, raw, textStyle);

        public override bool Image(ImageBGRA32 imageSource, Point3d position, Vector3d u, Vector3d v) =>
            Inner.Image(imageSource, position, u, v);

        public override bool Image(
            ImageBGRA32 imageSource,
            Point3d position,
            Vector3d u,
            Vector3d v,
            TransparencyMode transparencyMode
        ) => Inner.Image(imageSource, position, u, v, transparencyMode);

        public override bool WorldLine(Point3d startPoint, Point3d endPoint) => Inner.WorldLine(startPoint, endPoint);

        public override bool PushModelTransform(Matrix3d matrix) => Inner.PushModelTransform(matrix);

        public override bool PushModelTransform(Vector3d normal) => Inner.PushModelTransform(normal);

        public override bool PopModelTransform() => Inner.PopModelTransform();

        public override bool PushClipBoundary(ClipBoundary boundary) => Inner.PushClipBoundary(boundary);

        public override void PopClipBoundary() => Inner.PopClipBoundary();
    }
}
