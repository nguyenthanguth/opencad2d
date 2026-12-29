using System;
using System.Collections;
using System.Collections.Generic;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;
using Point3d = OpenCAD2D.Geometry.Point3d;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>A face of three or four corners in space, as AutoCAD's <c>Face</c>, each edge shown or hidden.</summary>
    public class Face : Entity
    {
        /// <summary>Makes a face of no size at the origin, in no drawing.</summary>
        public Face()
            : base(new DxfFace()) { }

        /// <summary>Makes a face of four corners, in no drawing.</summary>
        /// <param name="pointer1">The first corner.</param>
        /// <param name="pointer2">The second.</param>
        /// <param name="pointer3">The third.</param>
        /// <param name="pointer4">The fourth.</param>
        /// <param name="value1">Whether the first edge is shown.</param>
        /// <param name="value2">Whether the second is.</param>
        /// <param name="value3">Whether the third is.</param>
        /// <param name="value4">Whether the fourth is.</param>
        public Face(
            Point3d pointer1,
            Point3d pointer2,
            Point3d pointer3,
            Point3d pointer4,
            bool value1,
            bool value2,
            bool value3,
            bool value4
        )
            : base(
                Wrapping.Made(() =>
                    new DxfFace(
                        Wrapping.To(pointer1),
                        Wrapping.To(pointer2),
                        Wrapping.To(pointer3),
                        Wrapping.To(pointer4),
                        value1,
                        value2,
                        value3,
                        value4
                    )
                )
            ) { }

        /// <summary>Makes a face of three corners, the fourth the third, in no drawing.</summary>
        /// <param name="pointer1">The first corner.</param>
        /// <param name="pointer2">The second.</param>
        /// <param name="pointer3">The third.</param>
        /// <param name="value1">Whether the first edge is shown.</param>
        /// <param name="value2">Whether the second is.</param>
        /// <param name="value3">Whether the third is.</param>
        /// <param name="value4">Whether the fourth is.</param>
        public Face(
            Point3d pointer1,
            Point3d pointer2,
            Point3d pointer3,
            bool value1,
            bool value2,
            bool value3,
            bool value4
        )
            : this(pointer1, pointer2, pointer3, pointer3, value1, value2, value3, value4) { }

        internal Face(Database database, ulong handle)
            : base(database, handle) { }

        private DxfFace Own => (DxfFace)Dxf;

        /// <summary>Gets a corner.</summary>
        /// <param name="value">0 to 3.</param>
        /// <returns>The point.</returns>
        /// <exception cref="Runtime.Exception">eInvalidIndex outside 0 to 3.</exception>
        public Point3d GetVertexAt(short value) => Wrapping.From(Own.GetVertexAt(Corner(value)));

        /// <summary>Moves a corner.</summary>
        /// <param name="vertexIndex">0 to 3.</param>
        /// <param name="vertexPosition">Where it goes.</param>
        public void SetVertexAt(short vertexIndex, Point3d vertexPosition)
        {
            Corner(vertexIndex);
            Change<DxfFace>(f => f.SetVertexAt(vertexIndex, Wrapping.To(vertexPosition)));
        }

        /// <summary>Gets whether the edge from a corner is shown.</summary>
        /// <param name="vertexIndex">0 to 3.</param>
        /// <returns>True where it is.</returns>
        public bool IsEdgeVisibleAt(short vertexIndex) => Own.IsEdgeVisibleAt(Corner(vertexIndex));

        /// <summary>Shows the edge from a corner.</summary>
        /// <param name="vertexIndex">0 to 3.</param>
        public void MakeEdgeVisibleAt(short vertexIndex)
        {
            Corner(vertexIndex);
            Change<DxfFace>(f => f.MakeEdgeVisibleAt(vertexIndex));
        }

        /// <summary>Hides the edge from a corner.</summary>
        /// <param name="vertexIndex">0 to 3.</param>
        public void MakeEdgeInvisibleAt(short vertexIndex)
        {
            Corner(vertexIndex);
            Change<DxfFace>(f => f.MakeEdgeInvisibleAt(vertexIndex));
        }

        private static short Corner(short index)
        {
            Wrapping.Corner(index);
            return index;
        }
    }

    /// <summary>A mesh of points and the faces between them, as AutoCAD's <c>PolyFaceMesh</c>.</summary>
    public class PolyFaceMesh : Entity, IEnumerable
    {
        /// <summary>Makes a mesh of nothing, in no drawing.</summary>
        public PolyFaceMesh()
            : base(new DxfPolyFaceMesh()) { }

        internal PolyFaceMesh(Database database, ulong handle)
            : base(database, handle) { }

        private DxfPolyFaceMesh Own => (DxfPolyFaceMesh)Dxf;

        /// <summary>Gets the number of points.</summary>
        public int NumVertices => Own.NumVertices;

        /// <summary>Gets the number of faces.</summary>
        public int NumFaces => Own.NumFaces;

        /// <summary>Walks the points and faces: ids in a drawing, the objects themselves in none.</summary>
        /// <returns>The walker.</returns>
        public virtual IEnumerator GetEnumerator() => Followers(Records());

        /// <summary>Adds a point to the mesh of a drawing.</summary>
        /// <param name="vertexToAppend">A point of no drawing, to be given to the transaction.</param>
        /// <returns>Its id.</returns>
        public ObjectId AppendVertex(PolyFaceMeshVertex vertexToAppend) =>
            Adding<DxfPolyFaceMesh>(vertexToAppend, m => m.AppendVertex(Record<DxfPolyFaceMeshVertex>(vertexToAppend)));

        /// <summary>Adds a face to the mesh of a drawing.</summary>
        /// <param name="toAppend">A face of no drawing, to be given to the transaction.</param>
        /// <returns>Its id.</returns>
        public ObjectId AppendFaceRecord(FaceRecord toAppend) =>
            Adding<DxfPolyFaceMesh>(toAppend, m => m.AppendFaceRecord(Record<DxfFaceRecord>(toAppend)));

        private IEnumerable<DxfEntity> Records()
        {
            using IEnumerator<DxfVertex> walk = Own.GetEnumerator();

            while (walk.MoveNext())
            {
                yield return walk.Current;
            }
        }
    }

    /// <summary>A point of a <see cref="PolyFaceMesh"/>, as AutoCAD's <c>PolyFaceMeshVertex</c>.</summary>
    public class PolyFaceMeshVertex : Vertex
    {
        /// <summary>Makes a point at the origin, in no drawing.</summary>
        public PolyFaceMeshVertex()
            : base(new DxfPolyFaceMeshVertex()) { }

        /// <summary>Makes a point, in no drawing.</summary>
        /// <param name="position">Where it is.</param>
        public PolyFaceMeshVertex(Point3d position)
            : base(Wrapping.Made(() => new DxfPolyFaceMeshVertex(Wrapping.To(position)))) { }

        internal PolyFaceMeshVertex(Database database, ulong handle)
            : base(database, handle) { }

        /// <summary>Gets or sets where the point is.</summary>
        public Point3d Position
        {
            get => Wrapping.From(((DxfPolyFaceMeshVertex)Dxf).Position);
            set => Change<DxfPolyFaceMeshVertex>(v => v.Position = Wrapping.To(value));
        }
    }

    /// <summary>
    /// A face of a <see cref="PolyFaceMesh"/>, as AutoCAD's <c>FaceRecord</c>: four numbers of its points, from 1, one below
    /// 0 for a hidden edge.
    /// </summary>
    public class FaceRecord : Vertex
    {
        /// <summary>Makes a face of no points, in no drawing.</summary>
        public FaceRecord()
            : base(new DxfFaceRecord()) { }

        /// <summary>Makes a face, in no drawing.</summary>
        /// <param name="vertex0">The first point's number.</param>
        /// <param name="vertex1">The second's.</param>
        /// <param name="vertex2">The third's.</param>
        /// <param name="vertex3">The fourth's.</param>
        public FaceRecord(short vertex0, short vertex1, short vertex2, short vertex3)
            : base(Wrapping.Made(() => new DxfFaceRecord(vertex0, vertex1, vertex2, vertex3))) { }

        internal FaceRecord(Database database, ulong handle)
            : base(database, handle) { }

        private DxfFaceRecord Own => (DxfFaceRecord)Dxf;

        /// <summary>Gets the number of a corner's point; its sign says whether the edge from it is shown.</summary>
        /// <param name="faceIndex">0 to 3.</param>
        /// <returns>The number.</returns>
        public short GetVertexAt(short faceIndex)
        {
            Wrapping.Corner(faceIndex);
            short number = Own.GetVertexAt(faceIndex);
            return Own.IsEdgeVisibleAt(faceIndex) ? number : (short)-number;
        }

        /// <summary>Sets the point of a corner.</summary>
        /// <param name="faceIndex">0 to 3.</param>
        /// <param name="vertexIndex">The point's number.</param>
        public void SetVertexAt(short faceIndex, short vertexIndex)
        {
            Wrapping.Corner(faceIndex);
            Change<DxfFaceRecord>(f => f.SetVertexAt(faceIndex, vertexIndex));
        }

        /// <summary>Gets whether the edge from a corner is shown.</summary>
        /// <param name="faceIndex">0 to 3.</param>
        /// <returns>True where it is.</returns>
        public bool IsEdgeVisibleAt(short faceIndex)
        {
            Wrapping.Corner(faceIndex);
            return Own.IsEdgeVisibleAt(faceIndex);
        }

        /// <summary>Shows the edge from a corner.</summary>
        /// <param name="faceIndex">0 to 3.</param>
        public void MakeEdgeVisibleAt(short faceIndex)
        {
            Wrapping.Corner(faceIndex);
            Change<DxfFaceRecord>(f => f.MakeEdgeVisibleAt(faceIndex));
        }

        /// <summary>Hides the edge from a corner.</summary>
        /// <param name="faceIndex">0 to 3.</param>
        public void MakeEdgeInvisibleAt(short faceIndex)
        {
            Wrapping.Corner(faceIndex);
            Change<DxfFaceRecord>(f => f.MakeEdgeInvisibleAt(faceIndex));
        }
    }

    /// <summary>A grid of points, as AutoCAD's <c>PolygonMesh</c>: M rows of N.</summary>
    public class PolygonMesh : Entity, IEnumerable
    {
        /// <summary>Makes a mesh of nothing, in no drawing.</summary>
        public PolygonMesh()
            : base(new DxfPolygonMesh()) { }

        /// <summary>Makes a mesh, in no drawing.</summary>
        /// <param name="type">Simple or smoothed.</param>
        /// <param name="size">The points across M.</param>
        /// <param name="sizeValue">The points across N.</param>
        /// <param name="vertices">The points, M rows of N.</param>
        /// <param name="closedValue">Whether it closes in M.</param>
        /// <param name="closed">Whether it closes in N.</param>
        public PolygonMesh(
            PolyMeshType type,
            int size,
            int sizeValue,
            Point3dCollection vertices,
            bool closedValue,
            bool closed
        )
            : base(Make(type, size, sizeValue, vertices, closedValue, closed)) { }

        internal PolygonMesh(Database database, ulong handle)
            : base(database, handle) { }

        private DxfPolygonMesh Own => (DxfPolygonMesh)Dxf;

        /// <summary>Gets or sets the number of points across M.</summary>
        public short MSize
        {
            get => Own.MSize;
            set => Change<DxfPolygonMesh>(m => m.MSize = value);
        }

        /// <summary>Gets or sets the number of points across N.</summary>
        public short NSize
        {
            get => Own.NSize;
            set => Change<DxfPolygonMesh>(m => m.NSize = value);
        }

        /// <summary>Gets or sets the density of the smoothed surface across M.</summary>
        public short MSurfaceDensity
        {
            get => Own.MSurfaceDensity;
            set => Change<DxfPolygonMesh>(m => m.MSurfaceDensity = value);
        }

        /// <summary>Gets or sets the density of the smoothed surface across N.</summary>
        public short NSurfaceDensity
        {
            get => Own.NSurfaceDensity;
            set => Change<DxfPolygonMesh>(m => m.NSurfaceDensity = value);
        }

        /// <summary>Gets whether the mesh closes in M.</summary>
        public bool IsMClosed => Own.IsMClosed;

        /// <summary>Gets whether it closes in N.</summary>
        public bool IsNClosed => Own.IsNClosed;

        /// <summary>Gets or sets how the mesh is smoothed; set, the surface is made or taken away.</summary>
        public PolyMeshType PolyMeshType
        {
            get => (PolyMeshType)Own.PolyMeshType;
            set => ConvertToPolyMeshType(value);
        }

        /// <summary>Makes the mesh smoothed or not.</summary>
        /// <param name="newVal">What it is to be.</param>
        public void ConvertToPolyMeshType(PolyMeshType newVal) =>
            Change<DxfPolygonMesh>(m => m.ConvertToPolyMeshType((DxfPolyMeshType)newVal));

        /// <summary>Takes a smooth surface away.</summary>
        public void Straighten() => Change<DxfPolygonMesh>(m => m.Straighten());

        /// <summary>Smooths the mesh by the drawing's SURFTYPE, SURFU and SURFV.</summary>
        public void SurfaceFit() => Change<DxfPolygonMesh>(m => m.SurfaceFit());

        /// <summary>Smooths the mesh.</summary>
        /// <param name="surfType">How.</param>
        /// <param name="surfU">The density across M.</param>
        /// <param name="surfV">The density across N.</param>
        public void SurfaceFit(PolyMeshType surfType, int surfU, int surfV) =>
            Change<DxfPolygonMesh>(m => m.SurfaceFit((DxfPolyMeshType)surfType, surfU, surfV));

        /// <summary>Closes the mesh in M.</summary>
        public void MakeMClosed() => Change<DxfPolygonMesh>(m => m.MakeMClosed());

        /// <summary>Opens the mesh in M.</summary>
        public void MakeMOpen() => Change<DxfPolygonMesh>(m => m.MakeMOpen());

        /// <summary>Closes the mesh in N.</summary>
        public void MakeNClosed() => Change<DxfPolygonMesh>(m => m.MakeNClosed());

        /// <summary>Opens the mesh in N.</summary>
        public void MakeNOpen() => Change<DxfPolygonMesh>(m => m.MakeNOpen());

        /// <summary>Walks the points: ids in a drawing, the objects themselves in none.</summary>
        /// <returns>The walker.</returns>
        public IEnumerator GetEnumerator() => Followers(Records());

        /// <summary>Adds a point to the mesh of a drawing.</summary>
        /// <param name="toAppend">A point of no drawing, to be given to the transaction.</param>
        /// <returns>Its id.</returns>
        public ObjectId AppendVertex(PolygonMeshVertex toAppend) =>
            Adding<DxfPolygonMesh>(toAppend, m => m.AppendVertex(Record<DxfPolygonMeshVertex>(toAppend)));

        private IEnumerable<DxfEntity> Records()
        {
            using IEnumerator<DxfPolygonMeshVertex> walk = Own.GetEnumerator();

            while (walk.MoveNext())
            {
                yield return walk.Current;
            }
        }

        private static DxfPolygonMesh Make(
            PolyMeshType type,
            int size,
            int sizeValue,
            Point3dCollection vertices,
            bool closedValue,
            bool closed
        )
        {
            List<GeoPoint3> points = Spline.Points(vertices);
            return Wrapping.Made(() =>
                new DxfPolygonMesh((DxfPolyMeshType)type, size, sizeValue, points, closedValue, closed)
            );
        }
    }

    /// <summary>A point of a <see cref="PolygonMesh"/>, as AutoCAD's <c>PolygonMeshVertex</c>.</summary>
    public class PolygonMeshVertex : Vertex
    {
        /// <summary>Makes a point at the origin, in no drawing.</summary>
        public PolygonMeshVertex()
            : base(new DxfPolygonMeshVertex()) { }

        /// <summary>Makes a point, in no drawing.</summary>
        /// <param name="point">Where it is.</param>
        public PolygonMeshVertex(Point3d point)
            : base(Wrapping.Made(() => new DxfPolygonMeshVertex(Wrapping.To(point)))) { }

        internal PolygonMeshVertex(Database database, ulong handle)
            : base(database, handle) { }

        /// <summary>Gets or sets where the point is.</summary>
        public Point3d Position
        {
            get => Wrapping.From(((DxfPolygonMeshVertex)Dxf).Position);
            set => Change<DxfPolygonMeshVertex>(v => v.Position = Wrapping.To(value));
        }

        /// <summary>Gets what a smoothing made of the point.</summary>
        public Vertex3dType VertexType => (Vertex3dType)((DxfPolygonMeshVertex)Dxf).VertexType;
    }
}
