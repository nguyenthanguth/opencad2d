using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>
    /// A part of an object, as AutoCAD's <c>SubentityId</c>: its kind and its number. Of a line the edge is 1, the start -1,
    /// the end -3 and the middle -6; of a polyline the edges and the vertices are numbered from 1.
    /// </summary>
    public struct SubentityId
    {
        /// <summary>Makes the id of a part.</summary>
        /// <param name="type">The kind: an edge or a vertex.</param>
        /// <param name="i">The number.</param>
        public SubentityId(SubentityType type, IntPtr i)
        {
            Type = type;
            IndexPtr = i;
        }

        /// <summary>Gets the kind of the part.</summary>
        public readonly SubentityType Type { get; }

        /// <summary>Gets the number of the part.</summary>
        public readonly IntPtr IndexPtr { get; }

        /// <summary>Gets the id of no part.</summary>
        public static SubentityId Null => default;

        /// <summary>Compares two ids.</summary>
        /// <param name="a">One.</param>
        /// <param name="id">The other.</param>
        public static bool operator ==(SubentityId a, SubentityId id) => a.Equals((object)id);

        /// <summary>Compares two ids.</summary>
        /// <param name="a">One.</param>
        /// <param name="id">The other.</param>
        public static bool operator !=(SubentityId a, SubentityId id) => !a.Equals((object)id);

        /// <inheritdoc/>
        public override readonly bool Equals(object obj) =>
            obj is SubentityId other && Type == other.Type && IndexPtr == other.IndexPtr;

        /// <inheritdoc/>
        public override readonly int GetHashCode() => HashCode.Combine(Type, IndexPtr);
    }

    /// <summary>
    /// A part of an object of a drawing, as AutoCAD's <c>FullSubentityPath</c>: the ids that lead to the object and the part.
    /// </summary>
    public struct FullSubentityPath
    {
        private readonly ObjectId[] _ids;

        /// <summary>Makes the path of a part.</summary>
        /// <param name="ids">The object, last of the ids that lead to it.</param>
        /// <param name="index">The part.</param>
        public FullSubentityPath(ObjectId[] ids, SubentityId index)
        {
            ArgumentNullException.ThrowIfNull(ids);
            _ids = (ObjectId[])ids.Clone();
            SubentId = index;
        }

        /// <summary>Gets the part.</summary>
        public SubentityId SubentId { get; }

        /// <summary>Gets whether the path leads to nothing.</summary>
        public bool IsNull => _ids == null || _ids.Length == 0;

        /// <summary>Gets the path to nothing.</summary>
        public static FullSubentityPath Null => default;

        /// <summary>Gets the ids that lead to the object.</summary>
        /// <returns>A copy of them.</returns>
        public ObjectId[] GetObjectIds() => _ids == null ? Array.Empty<ObjectId>() : (ObjectId[])_ids.Clone();

        /// <summary>Compares two paths.</summary>
        /// <param name="a">One.</param>
        /// <param name="b">The other.</param>
        public static bool operator ==(FullSubentityPath a, FullSubentityPath b) => a.Equals((object)b);

        /// <summary>Compares two paths.</summary>
        /// <param name="a">One.</param>
        /// <param name="b">The other.</param>
        public static bool operator !=(FullSubentityPath a, FullSubentityPath b) => !a.Equals((object)b);

        /// <inheritdoc/>
        public override bool Equals(object obj) =>
            obj is FullSubentityPath other
            && SubentId == other.SubentId
            && GetObjectIds().SequenceEqual(other.GetObjectIds());

        /// <inheritdoc/>
        public override int GetHashCode() => HashCode.Combine(IsNull ? default : _ids[^1], SubentId);
    }

    /// <summary>
    /// The parts of an object constraints are tied to, as AutoCAD's <c>AssocPersSubentityIdPE</c>: of a line, a circle, an
    /// arc, a lightweight polyline, an ellipse, a point and a text. A tool gets it of an entity with
    /// <see cref="RXObject.QueryX"/> and <see cref="RXObject.Create(IntPtr, bool)"/>, or makes one.
    /// </summary>
    public class AssocPersSubentityIdPE : RXObject
    {
        // The numbers AutoCAD 2021 gives: the points of a line or an arc, and of a polyline what is added to a segment's.
        private const int Start = -1;
        private const int End = -3;
        private const int Centre = -5;
        private const int Middle = -6;
        private const int ArcCentre = 1000000;
        private const int SegmentMiddle = 10000000;

        /// <summary>Makes one.</summary>
        public AssocPersSubentityIdPE() { }

        /// <summary>Gives the edges or the vertices of an object.</summary>
        /// <param name="entity">The object.</param>
        /// <param name="subentType">Edges or vertices.</param>
        /// <returns>Their ids; none for an object that has none.</returns>
        public virtual SubentityId[] GetAllSubentities(Entity entity, SubentityType subentType)
        {
            ArgumentNullException.ThrowIfNull(entity);
            DxfEntity shape = (DxfEntity)entity.Dxf;
            IEnumerable<int> numbers = subentType switch
            {
                SubentityType.Edge => shape switch
                {
                    DxfLine or DxfCircle or DxfArc or DxfEllipse => new[] { 1 },
                    DxfPolyline polyline => Enumerable.Range(0, Segments(polyline)).Select(i => Ids(polyline)[i]),
                    _ => Array.Empty<int>(),
                },
                SubentityType.Vertex => shape switch
                {
                    DxfLine => new[] { Start, End, Middle },
                    DxfCircle or DxfEllipse => new[] { Centre },
                    DxfArc => new[] { Start, End, Centre, Middle },
                    DxfPolyline polyline => Vertices(polyline),
                    DxfDBPoint or DxfDBText or DxfMText => new[] { Start },
                    _ => Array.Empty<int>(),
                },
                _ => Array.Empty<int>(),
            };
            return numbers.Select(n => new SubentityId(subentType, n)).ToArray();
        }

        /// <summary>Gives where a vertex is.</summary>
        /// <param name="entity">The object.</param>
        /// <param name="vertexSubentId">The vertex.</param>
        /// <returns>The point, in world coordinates.</returns>
        /// <exception cref="Runtime.Exception">eInvalidInput for no vertex of the object.</exception>
        public virtual Point3d GetVertexSubentityGeometry(Entity entity, SubentityId vertexSubentId)
        {
            ArgumentNullException.ThrowIfNull(entity);

            if (!GetAllSubentities(entity, SubentityType.Vertex).Contains(vertexSubentId))
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }

            int n = (int)vertexSubentId.IndexPtr;

            switch (entity)
            {
                case Line line:
                    return n == Start ? line.StartPoint
                        : n == End ? line.EndPoint
                        : line.StartPoint + (line.EndPoint - line.StartPoint) * 0.5;
                case Circle circle:
                    return circle.Center;
                case Ellipse ellipse:
                    return ellipse.Center;
                case Arc arc:
                    return n == Start ? arc.StartPoint
                        : n == End ? arc.EndPoint
                        : n == Centre ? arc.Center
                        : arc.GetPointAtParameter((arc.StartParam + arc.EndParam) / 2.0);
                case Polyline polyline:
                    int[] ids = Ids((DxfPolyline)entity.Dxf);
                    bool middle = n > SegmentMiddle;
                    bool centre = !middle && n > ArcCentre;
                    int segment = Array.IndexOf(
                        ids,
                        n
                            - (
                                middle ? SegmentMiddle
                                : centre ? ArcCentre
                                : 0
                            )
                    );
                    return middle ? polyline.GetPointAtParameter(segment + 0.5)
                        : centre ? polyline.GetArcSegmentAt(segment).Center
                        : polyline.GetPoint3dAt(segment);
                case DBPoint point:
                    return point.Position;
                case DBText text:
                    return text.Position;
                case MText words:
                    return words.Location;
                default:
                    throw new Exception(ErrorStatus.InvalidInput);
            }
        }

        /// <summary>Gives the vertices of an edge.</summary>
        /// <param name="entity">The object.</param>
        /// <param name="edgeSubentId">The edge.</param>
        /// <param name="startVertexSubentId">Where it starts; <see cref="SubentityId.Null"/> for a circle.</param>
        /// <param name="endVertexSubentId">Where it ends; <see cref="SubentityId.Null"/> for a circle.</param>
        /// <param name="otherVertexSubentIds">The centre and the middle, as it has them.</param>
        /// <exception cref="Runtime.Exception">eInvalidInput for no edge of the object.</exception>
        public virtual void GetEdgeVertexSubentities(
            Entity entity,
            SubentityId edgeSubentId,
            ref SubentityId startVertexSubentId,
            ref SubentityId endVertexSubentId,
            ref SubentityId[] otherVertexSubentIds
        )
        {
            ArgumentNullException.ThrowIfNull(entity);

            if (!GetAllSubentities(entity, SubentityType.Edge).Contains(edgeSubentId))
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }

            static SubentityId Vertex(int n) => new(SubentityType.Vertex, n);
            startVertexSubentId = SubentityId.Null;
            endVertexSubentId = SubentityId.Null;

            switch ((DxfEntity)entity.Dxf)
            {
                case DxfLine:
                    startVertexSubentId = Vertex(Start);
                    endVertexSubentId = Vertex(End);
                    otherVertexSubentIds = new[] { Vertex(Middle) };
                    break;
                case DxfArc:
                    startVertexSubentId = Vertex(Start);
                    endVertexSubentId = Vertex(End);
                    otherVertexSubentIds = new[] { Vertex(Centre), Vertex(Middle) };
                    break;
                case DxfPolyline polyline:
                    int[] ids = Ids(polyline);
                    int id = (int)edgeSubentId.IndexPtr;
                    int segment = Array.IndexOf(ids, id);
                    startVertexSubentId = Vertex(id);
                    endVertexSubentId = Vertex(ids[(segment + 1) % ids.Length]);
                    otherVertexSubentIds =
                        polyline.GetBulgeAt(segment) == 0.0
                            ? new[] { Vertex(SegmentMiddle + id) }
                            : new[] { Vertex(ArcCentre + id), Vertex(SegmentMiddle + id) };
                    break;
                default:
                    otherVertexSubentIds = new[] { Vertex(Centre) };
                    break;
            }
        }

        private static int Segments(DxfPolyline polyline) =>
            polyline.Closed ? polyline.NumberOfVertices : Math.Max(0, polyline.NumberOfVertices - 1);

        // The numbers of the vertices: their ids, or their places from 1 where they have none.
        internal static int[] Ids(DxfPolyline polyline) =>
            CadConstraintStore.VertexIdsOf(polyline, polyline.NumberOfVertices);

        // Each vertex, after it the centre of its arc and the middle of its segment.
        private static IEnumerable<int> Vertices(DxfPolyline polyline)
        {
            int[] ids = Ids(polyline);
            int segments = Segments(polyline);

            for (int i = 0; i < ids.Length; i++)
            {
                yield return ids[i];

                if (i >= segments)
                {
                    continue;
                }

                if (polyline.GetBulgeAt(i) != 0.0)
                {
                    yield return ArcCentre + ids[i];
                }

                yield return SegmentMiddle + ids[i];
            }
        }

        // What a part of an object is to the constraints: the object or the segment whole, or one of its points; null for a
        // part it has not.
        internal static CadRef RefOf(DxfEntity entity, SubentityId part)
        {
            long n = (long)part.IndexPtr;
            bool edge = part.Type == SubentityType.Edge;

            if (entity is DxfPolyline polyline)
            {
                int[] ids = Ids(polyline);
                int segments = Segments(polyline);
                bool middle = !edge && n > SegmentMiddle;
                bool centre = !edge && !middle && n > ArcCentre;
                int at = Array.IndexOf(
                    ids,
                    (int)(
                        n
                        - (
                            middle ? SegmentMiddle
                            : centre ? ArcCentre
                            : 0
                        )
                    )
                );

                if (
                    at < 0
                    || (edge || middle || centre) && at >= segments
                    || !edge && part.Type != SubentityType.Vertex
                )
                {
                    return null;
                }

                // The last vertex of an open polyline is the end of the last segment.
                bool last = !edge && at >= segments;
                CadPart of =
                    edge ? CadPart.Whole
                    : middle ? CadPart.Mid
                    : centre ? CadPart.Center
                    : last ? CadPart.End
                    : CadPart.Start;
                return new CadRef(entity.Handle, last ? at - 1 : at, of);
            }

            if (edge)
            {
                return n == 1 && entity is DxfLine or DxfCircle or DxfArc or DxfEllipse
                    ? new CadRef(entity.Handle, -1, CadPart.Whole)
                    : null;
            }

            CadPart? found = (entity, n) switch
            {
                (DxfLine or DxfArc, Start) => CadPart.Start,
                (DxfLine or DxfArc, End) => CadPart.End,
                (DxfLine or DxfArc, Middle) => CadPart.Mid,
                (DxfCircle or DxfArc or DxfEllipse, Centre) => CadPart.Center,
                _ => null,
            };
            return part.Type == SubentityType.Vertex && found is { } point
                ? new CadRef(entity.Handle, -1, point)
                : null;
        }

        // The number of the part a reference of the constraints is.
        internal static SubentityId IdOf(DxfEntity entity, CadRef reference)
        {
            if (entity is DxfPolyline polyline)
            {
                int[] ids = Ids(polyline);
                int s = reference.Segment;
                long n = reference.Part switch
                {
                    CadPart.Mid => SegmentMiddle + ids[s],
                    CadPart.Center => ArcCentre + ids[s],
                    CadPart.End => ids[(s + 1) % ids.Length],
                    _ => ids[s],
                };
                return new SubentityId(reference.IsPoint ? SubentityType.Vertex : SubentityType.Edge, (IntPtr)n);
            }

            return reference.Part switch
            {
                CadPart.Start => new SubentityId(SubentityType.Vertex, Start),
                CadPart.End => new SubentityId(SubentityType.Vertex, End),
                CadPart.Mid => new SubentityId(SubentityType.Vertex, Middle),
                CadPart.Center => new SubentityId(SubentityType.Vertex, Centre),
                _ => new SubentityId(SubentityType.Edge, 1),
            };
        }
    }
}
