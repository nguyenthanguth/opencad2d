using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Colors;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;

namespace OpenCAD2D.GraphicsInterface
{
    // What a jig shows under the cursor: entities of no drawing, or of the drawing, each under a transformation. Nothing
    // here is put into the drawing.
    internal sealed class JigPicture
    {
        private readonly List<(Matrix3d Under, DxfEntity Entity)> _shown = new();
        private readonly DxfDatabase _drawing;

        // What was put on new entities to show them, taken off again once they are drawn.
        private readonly List<Action> _undo = new();

        internal JigPicture(DxfDatabase drawing) => _drawing = drawing;

        internal void Add(Entity entity) => Add(entity, Matrix3d.Identity);

        internal void Add(Entity entity, Matrix3d under)
        {
            foreach (DxfEntity part in entity.Shown(_drawing, _undo))
            {
                _shown.Add((under, part));
            }
        }

        // Entities under one transformation of the plane are drawn together; another is applied to copies.
        internal IReadOnlyList<DisplayItem2> Items(DisplayBuilder builder)
        {
            var items = new List<DisplayItem2>();
            var together = new List<DxfEntity>();
            Matrix3d under = Matrix3d.Identity;

            void Flush()
            {
                if (together.Count > 0)
                {
                    items.AddRange(builder.BuildLoose(together, CadPreview.Flat(Wrapping.To(under))));
                    together.Clear();
                }
            }

            foreach ((Matrix3d transform, DxfEntity entity) in _shown)
            {
                DxfEntity one = entity;
                Matrix3d by = transform;

                if (!InPlan(by))
                {
                    one = (DxfEntity)entity.Clone();
                    one.TransformBy(Wrapping.To(by));
                    by = Matrix3d.Identity;
                }

                if (by != under)
                {
                    Flush();
                    under = by;
                }

                together.Add(one);
            }

            Flush();

            // The last put on first, so that an entity shown twice ends with what it had.
            for (int i = _undo.Count - 1; i >= 0; i--)
            {
                _undo[i]();
            }

            _undo.Clear();
            return items;
        }

        private static bool InPlan(Matrix3d m) =>
            Math.Abs(m[2, 0]) <= 1e-9
            && Math.Abs(m[2, 1]) <= 1e-9
            && Math.Abs(m[0, 2]) <= 1e-9
            && Math.Abs(m[1, 2]) <= 1e-9
            && m[2, 2] > 0.0;
    }

    internal sealed class JigWorldDraw : WorldDraw
    {
        private readonly JigGeometry _geometry;

        internal JigWorldDraw(JigPicture picture)
        {
            var traits = new JigTraits();
            _geometry = new JigGeometry(picture, traits);
            SubEntityTraits = traits;
        }

        public override bool IsDragging => true;

        public override GraphicsInterface.Geometry RawGeometry => _geometry;

        public override WorldGeometry Geometry => _geometry;

        public override SubEntityTraits SubEntityTraits { get; }
    }

    internal sealed class JigTraits : SubEntityTraits
    {
        private short _color = 256;
        private EntityColor _trueColor = EntityColor.FromIndex(256);
        private ObjectId _layer;
        private ObjectId _linetype;
        private double _scale = 1.0;
        private LineWeight _weight = LineWeight.ByLayer;
        private Transparency _transparency;
        private bool _colored;
        private bool _true;
        private bool _scaled;
        private bool _weighed;
        private bool _seen;

        public override short Color
        {
            get => _color;
            set
            {
                _color = value;
                _colored = true;
                _true = false;
            }
        }

        public override EntityColor TrueColor
        {
            get => _trueColor;
            set
            {
                _trueColor = value;
                _true = true;
                _colored = false;
            }
        }

        public override ObjectId Layer
        {
            get => _layer;
            set => _layer = value;
        }

        public override ObjectId LineType
        {
            get => _linetype;
            set => _linetype = value;
        }

        public override double LineTypeScale
        {
            get => _scale;
            set
            {
                _scale = value;
                _scaled = true;
            }
        }

        public override LineWeight LineWeight
        {
            get => _weight;
            set
            {
                _weight = value;
                _weighed = true;
            }
        }

        public override Transparency Transparency
        {
            get => _transparency;
            set
            {
                _transparency = value;
                _seen = true;
            }
        }

        // What was set goes on the entity the geometry made; the rest is the drawing's current, as for any new entity.
        internal void Dress(Entity entity)
        {
            if (_colored)
            {
                entity.ColorIndex = _color;
            }
            else if (_true)
            {
                entity.Color = Colors.Color.FromEntityColor(_trueColor);
            }

            if (!_layer.IsNull)
            {
                entity.LayerId = _layer;
            }

            if (!_linetype.IsNull)
            {
                entity.LinetypeId = _linetype;
            }

            if (_scaled)
            {
                entity.LinetypeScale = _scale;
            }

            if (_weighed)
            {
                entity.LineWeight = _weight;
            }

            if (_seen)
            {
                entity.Transparency = _transparency;
            }
        }
    }

    internal sealed class JigGeometry : WorldGeometry
    {
        private readonly JigPicture _picture;
        private readonly JigTraits _traits;
        private readonly Stack<Matrix3d> _pushed = new();

        internal JigGeometry(JigPicture picture, JigTraits traits)
        {
            _picture = picture;
            _traits = traits;
        }

        public override Matrix3d ModelToWorldTransform => _pushed.Count > 0 ? _pushed.Peek() : Matrix3d.Identity;

        public override Matrix3d WorldToModelTransform => ModelToWorldTransform.Inverse();

        public override bool PushModelTransform(Matrix3d matrix)
        {
            _pushed.Push(ModelToWorldTransform * matrix);
            return true;
        }

        public override bool PopModelTransform() => _pushed.TryPop(out _);

        public override bool Draw(Drawable value)
        {
            if (value is Entity entity)
            {
                _picture.Add(entity, ModelToWorldTransform);
            }

            return false;
        }

        private bool Put(Entity made)
        {
            using (made)
            {
                _traits.Dress(made);
                _picture.Add(made, ModelToWorldTransform);
            }

            return false;
        }

        public override bool WorldLine(Point3d startPoint, Point3d endPoint) => Put(new Line(startPoint, endPoint));

        public override bool Circle(Point3d center, double radius, Vector3d normal) =>
            Put(new Circle(center, normal, radius));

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

            if (arcType == ArcType.ArcChord)
            {
                WorldLine(first, last);
            }
            else if (arcType == ArcType.ArcSector)
            {
                WorldLine(center, first);
                WorldLine(center, last);
            }

            return false;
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

        public override bool Polyline(Point3dCollection points, Vector3d normal, IntPtr subEntityMarker) =>
            Segments(points, false);

        public override bool Polygon(Point3dCollection points) => Segments(points, true);

        private bool Segments(Point3dCollection points, bool closed)
        {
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
                return Draw(value);
            }

            var part = new DatabaseServices.Polyline();

            for (int i = 0; i <= segments && i <= of - fromIndex; i++)
            {
                int at = (fromIndex + i) % count;
                part.AddVertexAt(i, value.GetPoint2dAt(at), i < segments ? value.GetBulgeAt(at) : 0.0, 0.0, 0.0);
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
            var text = new DBText { Normal = normal, Position = position };
            Vector3d way = direction.TransformBy(Matrix3d.WorldToPlane(normal));
            text.Height = height;
            text.WidthFactor = width;
            text.Oblique = oblique;
            text.Rotation = Math.Atan2(way.Y, way.X);
            text.TextString = message ?? string.Empty;
            return Put(text);
        }
    }
}
