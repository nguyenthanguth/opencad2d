using System;
using System.Collections;
using System.Collections.Generic;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;
using Point3d = OpenCAD2D.Geometry.Point3d;
using Vector3d = OpenCAD2D.Geometry.Vector3d;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>What the vertices of a 2D or 3D polyline and the records of a mesh are, as AutoCAD's <c>Vertex</c>.</summary>
    public class Vertex : Entity
    {
        private protected Vertex(DxfEntity own)
            : base(own) { }

        private protected Vertex(Database database, ulong handle)
            : base(database, handle) { }
    }

    /// <summary>A vertex of a <see cref="Polyline2d"/>, as AutoCAD's <c>Vertex2d</c>.</summary>
    public class Vertex2d : Vertex
    {
        /// <summary>Makes a vertex at the origin, in no drawing.</summary>
        public Vertex2d()
            : base(new DxfVertex2d()) { }

        /// <summary>Makes a vertex, in no drawing.</summary>
        /// <param name="position">Its place in the polyline's own coordinates.</param>
        /// <param name="bulge">The bulge of the segment from it.</param>
        /// <param name="startWidth">The width at the start of that segment.</param>
        /// <param name="endWidth">The width at its end.</param>
        /// <param name="tangent">The direction a fit leaves it by, radians.</param>
        public Vertex2d(Point3d position, double bulge, double startWidth, double endWidth, double tangent)
            : base(Wrapping.Made(() => new DxfVertex2d(Wrapping.To(position), bulge, startWidth, endWidth, tangent)))
        { }

        internal Vertex2d(Database database, ulong handle)
            : base(database, handle) { }

        private DxfVertex2d Own => (DxfVertex2d)Dxf;

        /// <summary>Gets or sets where the vertex is, in the polyline's own coordinates.</summary>
        public Point3d Position
        {
            get => Wrapping.From(Own.Position);
            set => Change<DxfVertex2d>(v => v.Position = Wrapping.To(value));
        }

        /// <summary>Gets or sets the bulge of the segment from the vertex.</summary>
        public double Bulge
        {
            get => Own.Bulge;
            set => Change<DxfVertex2d>(v => v.Bulge = value);
        }

        /// <summary>Gets or sets the width at the start of the segment from the vertex.</summary>
        public double StartWidth
        {
            get => Own.StartWidth;
            set => Change<DxfVertex2d>(v => v.StartWidth = value);
        }

        /// <summary>Gets or sets the width at the end of that segment.</summary>
        public double EndWidth
        {
            get => Own.EndWidth;
            set => Change<DxfVertex2d>(v => v.EndWidth = value);
        }

        /// <summary>Gets or sets the direction a fit leaves the vertex by, radians.</summary>
        public double Tangent
        {
            get => Own.Tangent;
            set => Change<DxfVertex2d>(v => v.Tangent = value);
        }

        /// <summary>Gets or sets whether a fit takes <see cref="Tangent"/>.</summary>
        public bool TangentUsed
        {
            get => Own.TangentUsed;
            set => Change<DxfVertex2d>(v => v.TangentUsed = value);
        }

        /// <summary>Gets what a fit made of the vertex.</summary>
        public Vertex2dType VertexType => (Vertex2dType)Own.VertexType;
    }

    /// <summary>A vertex of a <see cref="Polyline3d"/>, as AutoCAD's <c>PolylineVertex3d</c>.</summary>
    public class PolylineVertex3d : Vertex
    {
        /// <summary>Makes a vertex at the origin, in no drawing.</summary>
        public PolylineVertex3d()
            : base(new DxfPolylineVertex3d()) { }

        /// <summary>Makes a vertex at a point of the world, in no drawing.</summary>
        /// <param name="param0">The point.</param>
        public PolylineVertex3d(Point3d param0)
            : base(Wrapping.Made(() => new DxfPolylineVertex3d(Wrapping.To(param0)))) { }

        internal PolylineVertex3d(Database database, ulong handle)
            : base(database, handle) { }

        /// <summary>Gets or sets where the vertex is.</summary>
        public Point3d Position
        {
            get => Wrapping.From(((DxfPolylineVertex3d)Dxf).Position);
            set => Change<DxfPolylineVertex3d>(v => v.Position = Wrapping.To(value));
        }

        /// <summary>Gets what a spline fit made of the vertex.</summary>
        public Vertex3dType VertexType => (Vertex3dType)((DxfPolylineVertex3d)Dxf).VertexType;
    }

    // The vertices of the old polylines and meshes: walked as ids of a drawing, as objects of no drawing, and added to.
    public abstract partial class Entity
    {
        // The ids of the records that follow an entity of a drawing; the objects themselves of one in none.
        private protected IEnumerator Followers(IEnumerable<DxfEntity> followers)
        {
            var found = new List<object>();

            foreach (DxfEntity follower in followers)
            {
                found.Add(Home == null ? Detached(follower) : Home.IdOf(follower));
            }

            return found.GetEnumerator();
        }

        // Puts a vertex of no drawing among the records of an entity of one; the vertex is in that drawing from then.
        private protected ObjectId Adding<T>(Vertex vertex, Action<T> add)
            where T : DxfEntity
        {
            ArgumentNullException.ThrowIfNull(vertex);
            RequireWrite();

            if (Home == null)
            {
                throw new Exception(ErrorStatus.NoDatabase);
            }

            if (vertex.Home != null)
            {
                throw new Exception(ErrorStatus.AlreadyInDB);
            }

            var made = (DxfEntity)vertex.Dxf;
            Change(add);
            Home.Adopt(vertex, made);
            return vertex.ObjectId;
        }

        // The record of a vertex that follows an entity, for what takes one that is there.
        private protected static T Record<T>(Entity vertex)
            where T : DxfEntity => vertex?.Dxf as T ?? throw new Exception(ErrorStatus.NotThatKindOfClass);
    }

    /// <summary>
    /// A polyline of the old kind, its vertices records of their own, as AutoCAD's <c>Polyline2d</c>: what a fit or a
    /// spline fit can be made of. A <c>foreach</c> gives the ids of the vertices.
    /// </summary>
    public class Polyline2d : Curve, IEnumerable
    {
        /// <summary>Makes a polyline of no vertices, in no drawing.</summary>
        public Polyline2d()
            : base(new DxfPolyline2d()) { }

        /// <summary>Makes a polyline through points, in no drawing.</summary>
        /// <param name="type">Simple, fitted or a spline.</param>
        /// <param name="vertices">The points.</param>
        /// <param name="elevation">The height of the plane.</param>
        /// <param name="closed">Whether the last vertex joins the first.</param>
        /// <param name="startWidth">The width every segment starts with.</param>
        /// <param name="endWidth">The width it ends with.</param>
        /// <param name="bulges">The bulge of each segment.</param>
        public Polyline2d(
            Poly2dType type,
            Point3dCollection vertices,
            double elevation,
            bool closed,
            double startWidth,
            double endWidth,
            DoubleCollection bulges
        )
            : base(Make(type, vertices, elevation, closed, startWidth, endWidth, bulges)) { }

        internal Polyline2d(Database database, ulong handle)
            : base(database, handle) { }

        private DxfPolyline2d Own => (DxfPolyline2d)Dxf;

        /// <summary>Gets or sets whether the last vertex joins the first.</summary>
        public new bool Closed
        {
            get => Own.Closed;
            set => Change<DxfPolyline2d>(p => p.Closed = value);
        }

        /// <summary>Gets or sets whether the polyline is fitted or a spline; set, the fit is made or taken away.</summary>
        public Poly2dType PolyType
        {
            get => (Poly2dType)Own.PolyType;
            set => ConvertToPolyType(value);
        }

        /// <summary>Gets or sets the height of the plane above the origin, along the normal.</summary>
        public double Elevation
        {
            get => Own.Elevation;
            set => Change<DxfPolyline2d>(p => p.Elevation = value);
        }

        /// <summary>Gets or sets the normal of the polyline's plane.</summary>
        public Vector3d Normal
        {
            get => Wrapping.From(Own.Normal);
            set => Change<DxfPolyline2d>(p => p.Normal = Wrapping.To(value.GetNormal()));
        }

        /// <summary>Gets or sets how far the polyline is drawn out into faces, along its normal.</summary>
        public double Thickness
        {
            get => Own.Thickness;
            set => Change<DxfPolyline2d>(p => p.Thickness = value);
        }

        /// <summary>Gets or sets the start width of a vertex that has none of its own.</summary>
        public double DefaultStartWidth
        {
            get => Own.DefaultStartWidth;
            set => Change<DxfPolyline2d>(p => p.DefaultStartWidth = value);
        }

        /// <summary>Gets or sets the end width of a vertex that has none of its own.</summary>
        public double DefaultEndWidth
        {
            get => Own.DefaultEndWidth;
            set => Change<DxfPolyline2d>(p => p.DefaultEndWidth = value);
        }

        /// <summary>Gets or sets the width of every segment.</summary>
        /// <exception cref="Runtime.Exception">eInvalidInput where the widths differ.</exception>
        public double ConstantWidth
        {
            get
            {
                double? width = null;

                foreach (DxfEntity record in Vertices())
                {
                    var vertex = (DxfVertex2d)record;
                    width ??= vertex.StartWidth;

                    if (vertex.StartWidth != width || vertex.EndWidth != width)
                    {
                        throw new Exception(ErrorStatus.InvalidInput);
                    }
                }

                return width ?? Own.DefaultStartWidth;
            }
            set => Change<DxfPolyline2d>(p => p.ConstantWidth = value);
        }

        /// <summary>Gets or sets whether the linetype runs on through the vertices.</summary>
        public bool LinetypeGenerationOn
        {
            get => Own.LinetypeGenerationOn;
            set => Change<DxfPolyline2d>(p => p.LinetypeGenerationOn = value);
        }

        /// <summary>Gets the length.</summary>
        public double Length => Own.GetEnumerator().MoveNext() ? Wrapping.Made(() => Own.Length) : 0.0;

        /// <summary>Walks the vertices: ids in a drawing, the vertices themselves in none.</summary>
        /// <returns>The walker.</returns>
        public virtual IEnumerator GetEnumerator() => Followers(Vertices());

        /// <summary>Gets where a vertex is in the world: at the polyline's elevation, whatever height it keeps.</summary>
        /// <param name="vertex">A vertex of the polyline.</param>
        /// <returns>The point.</returns>
        public Point3d VertexPosition(Vertex2d vertex) => World(Record<DxfVertex2d>(vertex).Position);

        // A vertex's place in the world, in the polyline's plane.
        internal Point3d World(GeoPoint3 position)
        {
            Vector3d up = Wrapping.From(Own.Normal).GetNormal();
            Vector3d x = Conics.AxisOf(up);
            return Point3d.Origin + (x * position.X) + (up.CrossProduct(x) * position.Y) + (up * Own.Elevation);
        }

        /// <summary>Adds a vertex at the end of the polyline of a drawing.</summary>
        /// <param name="vertexToAppend">A vertex of no drawing, to be given to the transaction.</param>
        /// <returns>Its id.</returns>
        /// <exception cref="Runtime.Exception">eNoDatabase while the polyline is in no drawing.</exception>
        public ObjectId AppendVertex(Vertex2d vertexToAppend) =>
            Adding<DxfPolyline2d>(vertexToAppend, p => p.AppendVertex(Record<DxfVertex2d>(vertexToAppend)));

        /// <summary>Adds a vertex at the end, of a polyline in no drawing.</summary>
        /// <param name="vertexToAppend">The vertex.</param>
        public void NonDBAppendVertex(Vertex2d vertexToAppend) =>
            Change<DxfPolyline2d>(p => p.NonDBAppendVertex(Record<DxfVertex2d>(vertexToAppend)));

        /// <summary>Puts a vertex in after another.</summary>
        /// <param name="vertexId">The vertex it follows.</param>
        /// <param name="newVertex">The vertex of no drawing.</param>
        /// <returns>Its id.</returns>
        public ObjectId InsertVertexAt(ObjectId vertexId, Vertex2d newVertex)
        {
            DxfVertex2d after = Vertices(vertexId);
            return Adding<DxfPolyline2d>(newVertex, p => p.InsertVertexAt(after, Record<DxfVertex2d>(newVertex)));
        }

        /// <summary>Puts a vertex in after another.</summary>
        /// <param name="indexVertex">The vertex it follows.</param>
        /// <param name="newVertex">The vertex of no drawing.</param>
        public void InsertVertexAt(Vertex2d indexVertex, Vertex2d newVertex)
        {
            DxfVertex2d after = Record<DxfVertex2d>(indexVertex);
            Adding<DxfPolyline2d>(newVertex, p => p.InsertVertexAt(after, Record<DxfVertex2d>(newVertex)));
        }

        /// <summary>Fits a curve of arcs through the vertices.</summary>
        public void CurveFit() => Change<DxfPolyline2d>(p => p.CurveFit());

        /// <summary>Fits a spline to the vertices, by the drawing's SPLINETYPE and SPLINESEGS.</summary>
        public void SplineFit() => Change<DxfPolyline2d>(p => p.SplineFit());

        /// <summary>Fits a spline to the vertices.</summary>
        /// <param name="value">Quadratic or cubic.</param>
        /// <param name="segments">The segments between two vertices.</param>
        public void SplineFit(Poly2dType value, int segments) =>
            Change<DxfPolyline2d>(p => p.SplineFit((DxfPoly2dType)value, segments));

        /// <summary>Takes a fit away.</summary>
        public void Straighten() => Change<DxfPolyline2d>(p => p.Straighten());

        /// <summary>Makes the polyline fitted, a spline or neither.</summary>
        /// <param name="newVal">What it is to be.</param>
        public void ConvertToPolyType(Poly2dType newVal) =>
            Change<DxfPolyline2d>(p => p.ConvertToPolyType((DxfPoly2dType)newVal));

        private IEnumerable<DxfEntity> Vertices()
        {
            using IEnumerator<DxfVertex2d> walk = Own.GetEnumerator();

            while (walk.MoveNext())
            {
                yield return walk.Current;
            }
        }

        private DxfVertex2d Vertices(ObjectId id)
        {
            foreach (DxfEntity vertex in Vertices())
            {
                if (Home != null && Home.IdOf(vertex) == id)
                {
                    return (DxfVertex2d)vertex;
                }
            }

            throw new Exception(ErrorStatus.UnknownHandle);
        }

        private static DxfPolyline2d Make(
            Poly2dType type,
            Point3dCollection vertices,
            double elevation,
            bool closed,
            double startWidth,
            double endWidth,
            DoubleCollection bulges
        )
        {
            ArgumentNullException.ThrowIfNull(vertices);
            var points = new List<GeoPoint3>();

            foreach (Point3d point in vertices)
            {
                points.Add(Wrapping.To(point));
            }

            var turns = new List<double>();

            for (int i = 0; i < (bulges?.Count ?? 0); i++)
            {
                turns.Add(bulges[i]);
            }

            return Wrapping.Made(() =>
                new DxfPolyline2d(
                    (DxfPoly2dType)type,
                    points,
                    elevation,
                    closed,
                    startWidth,
                    endWidth,
                    bulges == null ? null : turns
                )
            );
        }
    }

    /// <summary>
    /// A chain of straight segments in space, its vertices records of their own, as AutoCAD's <c>Polyline3d</c>. A
    /// <c>foreach</c> gives the ids of the vertices.
    /// </summary>
    public class Polyline3d : Curve, IEnumerable
    {
        /// <summary>Makes a polyline of no vertices, in no drawing.</summary>
        public Polyline3d()
            : base(new DxfPolyline3d()) { }

        /// <summary>Makes a polyline through points, in no drawing.</summary>
        /// <param name="type">Simple or a spline.</param>
        /// <param name="vertices">The points.</param>
        /// <param name="closed">Whether the last vertex joins the first.</param>
        public Polyline3d(Poly3dType type, Point3dCollection vertices, bool closed)
            : base(Make(type, vertices, closed)) { }

        internal Polyline3d(Database database, ulong handle)
            : base(database, handle) { }

        private DxfPolyline3d Own => (DxfPolyline3d)Dxf;

        /// <summary>Gets or sets whether the last vertex joins the first.</summary>
        public new bool Closed
        {
            get => Own.Closed;
            set => Change<DxfPolyline3d>(p => p.Closed = value);
        }

        /// <summary>Gets or sets whether the polyline is a spline; set, the fit is made or taken away.</summary>
        public Poly3dType PolyType
        {
            get => (Poly3dType)Own.PolyType;
            set => ConvertToPolyType(value);
        }

        /// <summary>Gets the length.</summary>
        /// <exception cref="Runtime.Exception">eNullExtents without a vertex.</exception>
        public double Length =>
            Own.GetEnumerator().MoveNext()
                ? Wrapping.Made(() => Own.Length)
                : throw new Exception(ErrorStatus.NullExtents);

        /// <summary>Walks the vertices: ids in a drawing, the vertices themselves in none.</summary>
        /// <returns>The walker.</returns>
        public virtual IEnumerator GetEnumerator() => Followers(Vertices());

        /// <summary>Adds a vertex at the end of the polyline of a drawing.</summary>
        /// <param name="vertexToAppend">A vertex of no drawing, to be given to the transaction.</param>
        /// <returns>Its id.</returns>
        /// <exception cref="Runtime.Exception">eNoDatabase while the polyline is in no drawing.</exception>
        public ObjectId AppendVertex(PolylineVertex3d vertexToAppend) =>
            Adding<DxfPolyline3d>(vertexToAppend, p => p.AppendVertex(Record<DxfPolylineVertex3d>(vertexToAppend)));

        /// <summary>Puts a vertex in after another.</summary>
        /// <param name="indexVertexId">The vertex it follows.</param>
        /// <param name="newVertex">The vertex of no drawing.</param>
        /// <returns>Its id.</returns>
        public ObjectId InsertVertexAt(ObjectId indexVertexId, PolylineVertex3d newVertex)
        {
            DxfPolylineVertex3d after = null;

            foreach (DxfEntity vertex in Vertices())
            {
                if (Home != null && Home.IdOf(vertex) == indexVertexId)
                {
                    after = (DxfPolylineVertex3d)vertex;
                }
            }

            return after == null
                ? throw new Exception(ErrorStatus.UnknownHandle)
                : Adding<DxfPolyline3d>(newVertex, p =>
                    p.InsertVertexAt(after, Record<DxfPolylineVertex3d>(newVertex))
                );
        }

        /// <summary>Puts a vertex in after another.</summary>
        /// <param name="indexVertex">The vertex it follows.</param>
        /// <param name="newVertex">The vertex of no drawing.</param>
        public void InsertVertexAt(PolylineVertex3d indexVertex, PolylineVertex3d newVertex)
        {
            DxfPolylineVertex3d after = Record<DxfPolylineVertex3d>(indexVertex);
            Adding<DxfPolyline3d>(newVertex, p => p.InsertVertexAt(after, Record<DxfPolylineVertex3d>(newVertex)));
        }

        /// <summary>Fits a spline to the vertices, by the drawing's SPLINETYPE and SPLINESEGS.</summary>
        public void SplineFit() => Change<DxfPolyline3d>(p => p.SplineFit());

        /// <summary>Fits a spline to the vertices.</summary>
        /// <param name="value">Quadratic or cubic.</param>
        /// <param name="segments">The segments between two vertices.</param>
        public void SplineFit(Poly3dType value, int segments) =>
            Change<DxfPolyline3d>(p => p.SplineFit((DxfPoly3dType)value, segments));

        /// <summary>Takes a spline fit away.</summary>
        public void Straighten() => Change<DxfPolyline3d>(p => p.Straighten());

        /// <summary>Makes the polyline a spline or not.</summary>
        /// <param name="newVal">What it is to be.</param>
        public void ConvertToPolyType(Poly3dType newVal) =>
            Change<DxfPolyline3d>(p => p.ConvertToPolyType((DxfPoly3dType)newVal));

        private IEnumerable<DxfEntity> Vertices()
        {
            using IEnumerator<DxfPolylineVertex3d> walk = Own.GetEnumerator();

            while (walk.MoveNext())
            {
                yield return walk.Current;
            }
        }

        private static DxfPolyline3d Make(Poly3dType type, Point3dCollection vertices, bool closed)
        {
            ArgumentNullException.ThrowIfNull(vertices);
            var points = new List<GeoPoint3>();

            foreach (Point3d point in vertices)
            {
                points.Add(Wrapping.To(point));
            }

            return Wrapping.Made(() => new DxfPolyline3d((DxfPoly3dType)type, points, closed));
        }
    }
}
