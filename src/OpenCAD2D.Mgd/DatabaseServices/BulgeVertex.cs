using System.Collections;
using OpenCAD2D.Geometry;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>
    /// A point of a plane with the bulge of the segment that leaves it, as AutoCAD's <c>BulgeVertex</c>: 0 is a line, 1 a
    /// half circle counter-clockwise.
    /// </summary>
    public sealed class BulgeVertex
    {
        /// <summary>Makes a vertex.</summary>
        /// <param name="point">The point of the plane.</param>
        /// <param name="bulge">The bulge of the segment from it.</param>
        public BulgeVertex(Point2d point, double bulge)
        {
            Vertex = point;
            Bulge = bulge;
        }

        /// <summary>Gets or sets the point of the plane.</summary>
        public Point2d Vertex { get; set; }

        /// <summary>Gets or sets the bulge of the segment from the point.</summary>
        public double Bulge { get; set; }
    }

    /// <summary>
    /// A list of <see cref="BulgeVertex"/>, as AutoCAD's <c>BulgeVertexCollection</c>. A vertex is found by being the one
    /// that was added, not by its point.
    /// </summary>
    public class BulgeVertexCollection : CollectionBase
    {
        /// <summary>Makes a list of no vertices.</summary>
        public BulgeVertexCollection() { }

        /// <summary>Gets or sets a vertex.</summary>
        /// <param name="index">From 0.</param>
        public BulgeVertex this[int index]
        {
            get => (BulgeVertex)InnerList[index];
            set => List[index] = value;
        }

        /// <summary>Adds a vertex at the end.</summary>
        /// <param name="value">The vertex.</param>
        /// <returns>Its index.</returns>
        public int Add(BulgeVertex value) => List.Add(value);

        /// <summary>Puts a vertex in before an index.</summary>
        /// <param name="index">From 0 to the count.</param>
        /// <param name="value">The vertex.</param>
        public void Insert(int index, BulgeVertex value) => List.Insert(index, value);

        /// <summary>Takes a vertex out; one that is not there changes nothing.</summary>
        /// <param name="value">The vertex.</param>
        public void Remove(BulgeVertex value)
        {
            int index = InnerList.IndexOf(value);

            if (index >= 0)
            {
                RemoveAt(index);
            }
        }

        /// <summary>Gets whether a vertex is in the list.</summary>
        /// <param name="value">The vertex.</param>
        /// <returns>True where it is.</returns>
        public bool Contains(BulgeVertex value) => InnerList.Contains(value);

        /// <summary>Gets where a vertex is in the list.</summary>
        /// <param name="value">The vertex.</param>
        /// <returns>The index, -1 where it is not there.</returns>
        public int IndexOf(BulgeVertex value) => InnerList.IndexOf(value);

        /// <summary>Copies the vertices into an array.</summary>
        /// <param name="array">The array.</param>
        /// <param name="index">Where in it the first goes.</param>
        public void CopyTo(BulgeVertex[] array, int index) => InnerList.CopyTo(array, index);

        /// <summary>Takes anything, nothing too, as AutoCAD's list does.</summary>
        /// <param name="value">What is put in.</param>
        protected override void OnValidate(object value) { }
    }
}
