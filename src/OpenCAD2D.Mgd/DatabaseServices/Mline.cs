using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;
using Matrix3d = OpenCAD2D.Geometry.Matrix3d;
using Point3d = OpenCAD2D.Geometry.Point3d;
using Vector3d = OpenCAD2D.Geometry.Vector3d;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>
    /// A multiline, as AutoCAD's <c>Mline</c>: a path of straight segments drawn as the parallel lines of a
    /// <see cref="MlineStyle"/>. One of the style STANDARD at scale 20 through (0, 0), (100, 0) and (100, 100), justified at
    /// its middle, fills the box from (0, -10) to (110, 100).
    /// </summary>
    /// <remarks>
    /// A new one has no normal, and <see cref="AppendSegment"/> refuses it (eInvalidNormal) until <see cref="Normal"/> is set,
    /// as AutoCAD 2021 does. Points are laid on the plane through the first vertex. In a drawing the multiline has two
    /// vertices or more, three closed, and no two in a row at one point.
    /// </remarks>
    public class Mline : Entity
    {
        // What a multiline in no drawing is made of; one in a drawing is read from its record.
        private sealed class Draft
        {
            internal readonly List<Point3d> Points = new List<Point3d>();
            internal ObjectId Style;
            internal double Scale = 1.0;
            internal MlineJustification Justification = MlineJustification.Zero;
            internal Vector3d Normal;
            internal bool Closed;
            internal bool NoStartCaps;
            internal bool NoEndCaps;

            internal Draft Copy()
            {
                var made = new Draft
                {
                    Style = Style,
                    Scale = Scale,
                    Justification = Justification,
                    Normal = Normal,
                    Closed = Closed,
                    NoStartCaps = NoStartCaps,
                    NoEndCaps = NoEndCaps,
                };
                made.Points.AddRange(Points);
                return made;
            }
        }

        private static readonly ConditionalWeakTable<DxfEntity, Draft> Drafts =
            new ConditionalWeakTable<DxfEntity, Draft>();

        // A record the library can hold for a multiline that is in no drawing: its data is never read.
        private static readonly Lazy<DxfMlineStyle> Placeholder = new Lazy<DxfMlineStyle>(() =>
            new DxfDatabase("AC1032").AddMlineStyle("PLACEHOLDER", new DxfMlineStyleSettings())
        );

        private static readonly Lazy<DxfUnknownEntity> Empty = new Lazy<DxfUnknownEntity>(() =>
        {
            var builder = new DxfMlineBuilder(Placeholder.Value);
            builder.Points.Add(new GeoPoint3(0, 0, 0));
            builder.Points.Add(new GeoPoint3(1, 0, 0));
            return builder.Build();
        });

        /// <summary>Makes a multiline of no vertices, in no drawing: scale 1, justified at its middle, with no style and no normal.</summary>
        public Mline()
            : base(Blank())
        {
            Drafts.Add((DxfEntity)Dxf, new Draft());
        }

        internal Mline(Database database, ulong handle)
            : base(database, handle) { }

        private DxfUnknownEntity Own => (DxfUnknownEntity)Dxf;

        private Draft Kept => Home == null && Drafts.TryGetValue(Own, out Draft draft) ? draft : null;

        /// <summary>Gets how many vertices the multiline has.</summary>
        public int NumberOfVertices => Kept is { } draft ? draft.Points.Count : Read().Points.Count;

        /// <summary>Gets a vertex; an index the multiline has not gives the first one, as AutoCAD 2021 does.</summary>
        /// <param name="index">The index, from 0.</param>
        /// <returns>The point.</returns>
        /// <exception cref="Runtime.Exception">eInvalidInput for a multiline of no vertices.</exception>
        public Point3d VertexAt(int index)
        {
            IReadOnlyList<Point3d> points = Points();

            if (points.Count == 0)
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }

            return points[index < 0 || index >= points.Count ? 0 : index];
        }

        /// <summary>Gets or sets the style; one of the drawing's multiline styles.</summary>
        public ObjectId Style
        {
            get => Kept is { } draft ? draft.Style : Home.IdOf(Read().Style);
            set
            {
                if (value.IsNull)
                {
                    throw new Exception(ErrorStatus.NullObjectId);
                }

                if (Home != null && !ReferenceEquals(value.Database, Home))
                {
                    throw new Exception(ErrorStatus.WrongDatabase);
                }

                DxfMlineStyle style =
                    value.Database.Find(value.Number) as DxfMlineStyle ?? throw new Exception(ErrorStatus.InvalidInput);
                Edit(draft => draft.Style = value, builder => builder.Style = style);
            }
        }

        /// <summary>Gets or sets what the style's offsets are multiplied by: STANDARD, 1 wide, is 20 wide at 20.</summary>
        public double Scale
        {
            get => Kept is { } draft ? draft.Scale : Read().Scale;
            set
            {
                if (!double.IsFinite(value))
                {
                    throw new Exception(ErrorStatus.InvalidInput);
                }

                Edit(draft => draft.Scale = value, builder => builder.Scale = value);
            }
        }

        /// <summary>Gets or sets which line of the multiline runs through the vertices; a new one is justified at its middle.</summary>
        /// <exception cref="Runtime.Exception">eInvalidInput for a number that is no justification.</exception>
        public MlineJustification Justification
        {
            get => Kept is { } draft ? draft.Justification : (MlineJustification)(int)Read().Justification;
            set
            {
                if (value < MlineJustification.Top || value > MlineJustification.Bottom)
                {
                    throw new Exception(ErrorStatus.InvalidInput);
                }

                Edit(
                    draft => draft.Justification = value,
                    builder => builder.Justification = (DxfMlineJustification)(int)value
                );
            }
        }

        /// <summary>Gets or sets whether the last vertex is joined to the first; it takes three vertices or more.</summary>
        public bool IsClosed
        {
            get => Kept is { } draft ? draft.Closed : Read().IsClosed;
            set
            {
                if (value && NumberOfVertices < 3)
                {
                    throw new Exception(ErrorStatus.InvalidInput);
                }

                Edit(draft => draft.Closed = value, builder => builder.IsClosed = value);
            }
        }

        /// <summary>Gets or sets the normal of the plane the multiline lies in; all noughts until a new one is given it.</summary>
        /// <exception cref="Runtime.Exception">eAmbiguousInput for a vector of no length.</exception>
        public Vector3d Normal
        {
            get => Kept is { } draft ? draft.Normal : Wrapping.From(Read().Normal).GetNormal();
            set
            {
                if (value.IsZeroLength())
                {
                    throw new Exception(ErrorStatus.AmbiguousInput);
                }

                Vector3d unit = value.GetNormal();
                Edit(draft => draft.Normal = unit, builder => builder.Normal = Wrapping.To(unit));
            }
        }

        /// <summary>Gets or sets whether the style's caps are left off the start (AutoCAD's spelling).</summary>
        public bool SupressStartCaps
        {
            get => Kept is { } draft ? draft.NoStartCaps : Read().SuppressStartCaps;
            set => Edit(draft => draft.NoStartCaps = value, builder => builder.SuppressStartCaps = value);
        }

        /// <summary>Gets or sets whether the style's caps are left off the end (AutoCAD's spelling).</summary>
        public bool SupressEndCaps
        {
            get => Kept is { } draft ? draft.NoEndCaps : Read().SuppressEndCaps;
            set => Edit(draft => draft.NoEndCaps = value, builder => builder.SuppressEndCaps = value);
        }

        /// <summary>Adds a vertex at the end, laid on the plane through the first vertex.</summary>
        /// <param name="newVertex">The point.</param>
        /// <exception cref="Runtime.Exception">
        /// eInvalidNormal before <see cref="Normal"/> is set; eInvalidInput for the point of the last vertex again, which
        /// AutoCAD 2021 keeps.
        /// </exception>
        public void AppendSegment(Point3d newVertex)
        {
            Vector3d normal = Normal;

            if (normal.IsZeroLength())
            {
                throw new Exception(ErrorStatus.InvalidNormal);
            }

            IReadOnlyList<Point3d> points = Points();
            Point3d point = points.Count == 0 ? newVertex : OnPlane(newVertex, points[0], normal);

            if (points.Count > 0 && point.IsEqualTo(points[points.Count - 1]))
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }

            Edit(draft => draft.Points.Add(point), builder => builder.Points.Add(Wrapping.To(point)));
        }

        /// <summary>Takes the last vertex away, whatever point is given, as AutoCAD 2021 does.</summary>
        /// <param name="lastVertex">Ignored.</param>
        /// <exception cref="Runtime.Exception">
        /// eInvalidInput for a multiline of no vertices, and for one in a drawing that would be left with one.
        /// </exception>
        public void RemoveLastSegment(Point3d lastVertex)
        {
            int count = NumberOfVertices;

            if (count == 0 || (Home != null && count <= 2))
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }

            Edit(
                draft =>
                {
                    draft.Points.RemoveAt(draft.Points.Count - 1);
                    draft.Closed &= draft.Points.Count >= 3;
                },
                builder =>
                {
                    builder.Points.RemoveAt(builder.Points.Count - 1);
                    builder.IsClosed &= builder.Points.Count >= 3;
                }
            );
        }

        /// <summary>Moves a vertex, laid on the plane of the multiline.</summary>
        /// <param name="index">The index, from 0.</param>
        /// <param name="newPosition">Where it goes.</param>
        /// <exception cref="Runtime.Exception">eInvalidInput for an index the multiline has not, or the point of a neighbour.</exception>
        public void MoveVertexAt(int index, Point3d newPosition)
        {
            IReadOnlyList<Point3d> points = Points();

            if (index < 0 || index >= points.Count)
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }

            Point3d point = points.Count < 2 ? newPosition : OnPlane(newPosition, points[index == 0 ? 1 : 0], Normal);
            Edit(draft => draft.Points[index] = point, builder => builder.MoveVertexAt(index, Wrapping.To(point)));
        }

        /// <summary>
        /// Gets the element of the style whose line a point lies on, from 0 in the order of the style, or -1: a multiline of
        /// STANDARD at scale 20 along the X axis, justified at its middle, has element 0 at y = 10 and element 1 at y = -10.
        /// </summary>
        /// <param name="pt">The point.</param>
        /// <returns>The index, or -1.</returns>
        /// <exception cref="Runtime.Exception">eNotImplementedYet for a multiline MLEDIT has cut.</exception>
        public int Element(Point3d pt)
        {
            (IReadOnlyList<DxfEntity> lines, DxfMlineBuilder builder) = Lines(true);

            if (builder == null)
            {
                return -1;
            }

            int elements = builder.Style.Elements.Count;
            int segments = builder.Points.Count - (builder.IsClosed ? 0 : 1);

            if (lines.Count != elements * segments)
            {
                throw new Exception(ErrorStatus.NotImplementedYet, "The element of a cut multiline is not told yet.");
            }

            GeoPoint3 point = Wrapping.To(pt);

            for (int i = 0; i < lines.Count; i++)
            {
                if (
                    ((DxfCurve)lines[i]).GetClosestPointTo(point, false).DistanceTo(point)
                    <= Tolerance.Global.EqualPoint
                )
                {
                    // The lines come segment by segment, in the order of the elements in each.
                    return i % elements;
                }
            }

            return -1;
        }

        /// <summary>
        /// Gets the point of the multiline's lines nearest a point; with <paramref name="extend"/> the point itself, as
        /// AutoCAD 2021 gives it.
        /// </summary>
        /// <param name="givenPoint">The point.</param>
        /// <param name="extend">Whether the lines are extended.</param>
        /// <param name="excludeCaps">Whether the caps are left out.</param>
        /// <returns>The point.</returns>
        public Point3d GetClosestPointTo(Point3d givenPoint, bool extend, bool excludeCaps)
        {
            if (extend)
            {
                return givenPoint;
            }

            GeoPoint3 point = Wrapping.To(givenPoint);
            (IReadOnlyList<DxfEntity> lines, _) = Lines(excludeCaps);
            GeoPoint3? nearest = null;
            double least = double.MaxValue;

            foreach (DxfCurve line in lines.OfType<DxfCurve>())
            {
                GeoPoint3 on = line.GetClosestPointTo(point, false);
                double distance = on.DistanceTo(point);

                if (distance < least)
                {
                    nearest = on;
                    least = distance;
                }
            }

            return nearest is { } found ? Wrapping.From(found) : throw new Exception(ErrorStatus.InvalidInput);
        }

        /// <summary>Gets the point of the multiline nearest a point as seen along a direction.</summary>
        /// <param name="givenPoint">The point.</param>
        /// <param name="normal">The direction of view.</param>
        /// <param name="extend">Whether the lines are extended.</param>
        /// <param name="excludeCaps">Whether the caps are left out.</param>
        /// <returns>The point.</returns>
        public Point3d GetClosestPointTo(Point3d givenPoint, Vector3d normal, bool extend, bool excludeCaps)
        {
            if (extend)
            {
                return givenPoint;
            }

            // The point where the line of sight meets the plane of the multiline, whose lines all lie in it.
            Vector3d up = Normal;
            double slope = normal.GetNormal().DotProduct(up);

            if (NumberOfVertices > 0 && Math.Abs(slope) > Tolerance.Global.EqualVector)
            {
                double along = (VertexAt(0) - givenPoint).DotProduct(up) / slope;
                givenPoint += normal.GetNormal() * along;
            }

            return GetClosestPointTo(givenPoint, false, excludeCaps);
        }

        /// <summary>Gets the box of the multiline's lines; nothing for one of fewer than two vertices.</summary>
        public override Extents3d GeometricExtents
        {
            get
            {
                (IReadOnlyList<DxfEntity> lines, _) = Lines(false);

                if (lines.Count == 0)
                {
                    return new Extents3d();
                }

                var box = new Extents3d();

                // The arcs of the caps have their own boxes.
                foreach (DxfEntity line in lines)
                {
                    GeoAabb3 one = line.GeometricExtents;
                    box.AddPoint(Wrapping.From(one.Min));
                    box.AddPoint(Wrapping.From(one.Max));
                }

                return box;
            }
        }

        // The vertices as they are, of the draft or of the record.
        internal IReadOnlyList<Point3d> Points() =>
            Kept is { } draft ? draft.Points : Read().Points.Select(Wrapping.From).ToList();

        private DxfMlineBuilder Read() => Wrapping.Made(() => new DxfMlineBuilder(Own));

        private void Edit(Action<Draft> draft, Action<DxfMlineBuilder> record)
        {
            if (Kept is { } kept)
            {
                RequireWrite();
                draft(kept);
                return;
            }

            Change<DxfUnknownEntity>(own =>
            {
                var builder = new DxfMlineBuilder(own);
                record(builder);
                builder.Rebuild(own);
            });
        }

        private static Point3d OnPlane(Point3d point, Point3d on, Vector3d normal)
        {
            double above = (point - on).DotProduct(normal);
            return point - (normal * above);
        }

        // A builder of the draft, for what is drawn of it; null where it has no style or fewer than two vertices.
        private DxfMlineBuilder Builder(Draft draft)
        {
            if (
                draft.Points.Count < 2
                || draft.Style.IsNull
                || !(draft.Style.Database.Find(draft.Style.Number) is DxfMlineStyle style)
            )
            {
                return null;
            }

            return Wrapping.Made(() =>
            {
                var builder = new DxfMlineBuilder(style)
                {
                    Scale = draft.Scale,
                    Justification = (DxfMlineJustification)(int)draft.Justification,
                    IsClosed = draft.Closed,
                    SuppressStartCaps = draft.NoStartCaps,
                    SuppressEndCaps = draft.NoEndCaps,
                    Normal = draft.Normal.IsZeroLength() ? new GeoVector3(0, 0, 1) : Wrapping.To(draft.Normal),
                };

                foreach (Point3d point in draft.Points)
                {
                    builder.Points.Add(Wrapping.To(point));
                }

                return builder;
            });
        }

        // The lines and arcs the multiline is drawn as, and the builder they came from.
        private (IReadOnlyList<DxfEntity>, DxfMlineBuilder) Lines(bool noCaps)
        {
            // One in a drawing is drawn as its record says, not as the style reads now.
            if (Kept == null && !noCaps)
            {
                return (Wrapping.Made(() => ((DxfEntity)Dxf).Explode()), Read());
            }

            DxfMlineBuilder builder = Kept is { } draft ? Builder(draft) : Read();

            if (builder == null)
            {
                return (Array.Empty<DxfEntity>(), null);
            }

            if (noCaps)
            {
                builder.SuppressStartCaps = true;
                builder.SuppressEndCaps = true;
            }

            DxfEntity look = (DxfEntity)Dxf;
            return (Wrapping.Made(() => CadCommands.MlinePieces(builder, look)), builder);
        }

        internal override IReadOnlyList<DxfEntity> Pieces() => Lines(false).Item1;

        private protected override ErrorStatus UnevenScale => ErrorStatus.InvalidInput;

        private protected override void Move(Matrix3d by)
        {
            if (Kept is { } draft)
            {
                RequireWrite();
                Turn(draft, by);
                return;
            }

            base.Move(by);
        }

        // What a transformation that scales alike does to a multiline in no drawing.
        private static void Turn(Draft draft, Matrix3d by)
        {
            double scale = by.GetScale();

            for (int i = 0; i < draft.Points.Count; i++)
            {
                draft.Points[i] = draft.Points[i].TransformBy(by);
            }

            if (!draft.Normal.IsZeroLength())
            {
                // A mirroring turns the normal over, so that the elements stay on their sides.
                Vector3d turned = draft.Normal.TransformBy(by).GetNormal();
                draft.Normal = by.GetDeterminant() < 0 ? turned.Negate() : turned;
            }

            draft.Scale *= scale;
        }

        private protected override Entity MovedCopy(Matrix3d by)
        {
            if (!by.IsUniscaledOrtho())
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }

            DxfEntity record = null;
            Refusals.Run(() => record = ((DxfEntity)Dxf).Clone());
            var copy = (Mline)AsCopied(Detached(record));
            Turn(copy.Kept, by);
            return copy;
        }

        private protected override DBObject AsCopied(DBObject copy)
        {
            Drafts.AddOrUpdate((DxfEntity)copy.Dxf, Kept is { } own ? own.Copy() : Taken());
            return copy;
        }

        // What the record holds, for a copy in no drawing.
        private Draft Taken()
        {
            DxfMlineBuilder builder = Read();
            var draft = new Draft
            {
                Style = Home.IdOf(builder.Style),
                Scale = builder.Scale,
                Justification = (MlineJustification)(int)builder.Justification,
                Normal = Wrapping.From(builder.Normal).GetNormal(),
                Closed = builder.IsClosed,
                NoStartCaps = builder.SuppressStartCaps,
                NoEndCaps = builder.SuppressEndCaps,
            };
            draft.Points.AddRange(builder.Points.Select(Wrapping.From));
            return draft;
        }

        // The record is made for the drawing the multiline is appended to: with its current style where none was set.
        internal override void Appending(Database drawing)
        {
            Draft draft = Kept;

            if (draft == null)
            {
                return;
            }

            if (draft.Style.IsNull)
            {
                draft.Style = drawing.CurrentMlineStyle();
            }

            if (!ReferenceEquals(draft.Style.Database, drawing))
            {
                throw new Exception(ErrorStatus.WrongDatabase);
            }

            if (draft.Points.Count < 2 || Builder(draft) is not { } builder)
            {
                throw new Exception(ErrorStatus.InvalidInput, "A multiline in a drawing has two vertices or more.");
            }

            // The record is written in place, its look kept.
            DxfUnknownEntity own = Own;
            Refusals.Run(() => builder.Rebuild(own));
        }

        // The grips and the stretch points are the vertices.
        internal void DragVertices(IReadOnlyCollection<int> indices, Vector3d offset)
        {
            foreach (int index in indices)
            {
                MoveVertexAt(index, VertexAt(index) + offset);
            }
        }

        private static DxfUnknownEntity Blank() => (DxfUnknownEntity)Empty.Value.Clone();
    }
}
