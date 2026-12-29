using System;
using System.Collections.Generic;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;
using Point2d = OpenCAD2D.Geometry.Point2d;
using Point3d = OpenCAD2D.Geometry.Point3d;
using Vector2d = OpenCAD2D.Geometry.Vector2d;
using Vector3d = OpenCAD2D.Geometry.Vector3d;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>
    /// A chain of lines and arcs in one plane, as AutoCAD's <c>Polyline</c>. Its vertices are points of the plane, each
    /// with the bulge of the segment that leaves it: 0 is a line, 1 a half circle counter-clockwise, the tangent of a
    /// quarter of the arc's angle in between.
    /// </summary>
    public class Polyline : Curve
    {
        /// <summary>Makes a polyline of no vertices, in no drawing.</summary>
        public Polyline()
            : base(new DxfPolyline()) { }

        /// <summary>Makes a polyline of no vertices, in no drawing.</summary>
        /// <param name="vertices">How many are expected.</param>
        public Polyline(int vertices)
            : base(new DxfPolyline()) { }

        internal Polyline(Database database, ulong handle)
            : base(database, handle) { }

        private DxfPolyline Own => (DxfPolyline)Dxf;

        /// <summary>Gets the number of vertices.</summary>
        public int NumberOfVertices => Own.NumberOfVertices;

        /// <summary>Gets or sets whether a segment goes from the last vertex to the first.</summary>
        public new bool Closed
        {
            get => Own.Closed;
            set => Change<DxfPolyline>(line => line.Closed = value);
        }

        /// <summary>Gets or sets the width of every segment, at both ends.</summary>
        /// <exception cref="Runtime.Exception">eInvalidInput where the widths differ, or one below 0 is set.</exception>
        public double ConstantWidth
        {
            get
            {
                DxfPolyline line = Own;
                int count = line.NumberOfVertices;

                if (count == 0)
                {
                    return 0.0;
                }

                double width = line.GetStartWidthAt(0);

                for (int i = 0; i < count; i++)
                {
                    if (line.GetStartWidthAt(i) != width || line.GetEndWidthAt(i) != width)
                    {
                        throw new Exception(ErrorStatus.InvalidInput);
                    }
                }

                return width;
            }
            set
            {
                if (value < 0.0)
                {
                    throw new Exception(ErrorStatus.InvalidInput);
                }

                Change<DxfPolyline>(line => line.ConstantWidth = value);
            }
        }

        /// <summary>Gets or sets the height of the plane above the origin, along the normal.</summary>
        public double Elevation
        {
            get => Own.Elevation;
            set => Change<DxfPolyline>(line => line.Elevation = value);
        }

        /// <summary>Gets or sets the normal of the polyline's plane.</summary>
        /// <exception cref="Runtime.Exception">eInvalidInput for a vector of no length.</exception>
        public Vector3d Normal
        {
            get => Wrapping.From(Own.Normal);
            set
            {
                if (value.Length < 1e-5)
                {
                    throw new Exception(ErrorStatus.InvalidInput);
                }

                Change<DxfPolyline>(line => line.Normal = Wrapping.To(value.GetNormal()));
            }
        }

        /// <summary>Gets or sets how far the polyline is drawn out into faces, along its normal.</summary>
        public double Thickness
        {
            get => Own.Thickness;
            set => Change<DxfPolyline>(line => line.Thickness = value);
        }

        /// <summary>Gets or sets whether the linetype runs on through the vertices.</summary>
        public bool Plinegen
        {
            get => Own.Plinegen;
            set => Change<DxfPolyline>(line => line.Plinegen = value);
        }

        /// <summary>Gets whether a segment is an arc.</summary>
        public bool HasBulges => Own.HasBulges;

        /// <summary>Gets whether a segment has a width.</summary>
        public bool HasWidth => Own.HasWidth;

        /// <summary>Gets whether every segment is a line.</summary>
        public bool IsOnlyLines => Own.IsOnlyLines;

        /// <summary>Gets the length.</summary>
        /// <exception cref="Runtime.Exception">eDegenerateGeometry without a vertex.</exception>
        public double Length
        {
            get
            {
                int count = Own.NumberOfVertices;
                return count == 0 ? throw new Exception(ErrorStatus.DegenerateGeometry)
                    : count == 1 ? 0.0
                    : Wrapping.Made(() => Own.Length);
            }
        }

        /// <summary>Gets a vertex as a point of the polyline's plane.</summary>
        /// <param name="index">The vertex, from 0.</param>
        /// <returns>The point.</returns>
        /// <exception cref="Runtime.Exception">eInvalidIndex for no such vertex.</exception>
        public Point2d GetPoint2dAt(int index)
        {
            DxfPolyline line = Own;
            return Wrapping.From(line.GetPoint2dAt(Vertex(line, index)));
        }

        /// <summary>Gets a vertex as a point of the world.</summary>
        /// <param name="value">The vertex, from 0.</param>
        /// <returns>The point.</returns>
        /// <exception cref="Runtime.Exception">eInvalidIndex for no such vertex.</exception>
        public Point3d GetPoint3dAt(int value)
        {
            DxfPolyline line = Own;
            return Wrapping.From(line.GetPoint3dAt(Vertex(line, value)));
        }

        /// <summary>Moves a vertex.</summary>
        /// <param name="index">The vertex.</param>
        /// <param name="pt">The point of the polyline's plane.</param>
        public void SetPointAt(int index, Point2d pt)
        {
            Vertex(index);
            Change<DxfPolyline>(line => line.SetPointAt(index, Wrapping.To(pt)));
        }

        /// <summary>Gets the bulge of the segment from a vertex.</summary>
        /// <param name="index">The vertex.</param>
        /// <returns>The bulge.</returns>
        public double GetBulgeAt(int index)
        {
            DxfPolyline line = Own;
            return line.GetBulgeAt(Vertex(line, index));
        }

        /// <summary>Sets the bulge of the segment from a vertex.</summary>
        /// <param name="index">The vertex.</param>
        /// <param name="bulge">The bulge.</param>
        public void SetBulgeAt(int index, double bulge)
        {
            Vertex(index);
            Change<DxfPolyline>(line => line.SetBulgeAt(index, bulge));
        }

        /// <summary>Gets the width at the start of the segment from a vertex.</summary>
        /// <param name="index">The vertex.</param>
        /// <returns>The width.</returns>
        public double GetStartWidthAt(int index)
        {
            DxfPolyline line = Own;
            return line.GetStartWidthAt(Vertex(line, index));
        }

        /// <summary>Gets the width at the end of the segment from a vertex.</summary>
        /// <param name="index">The vertex.</param>
        /// <returns>The width.</returns>
        public double GetEndWidthAt(int index)
        {
            DxfPolyline line = Own;
            return line.GetEndWidthAt(Vertex(line, index));
        }

        /// <summary>Sets the width at the start of the segment from a vertex.</summary>
        /// <param name="index">The vertex.</param>
        /// <param name="startWidth">The width.</param>
        public void SetStartWidthAt(int index, double startWidth)
        {
            Vertex(index);
            Change<DxfPolyline>(line => line.SetStartWidthAt(index, startWidth));
        }

        /// <summary>Sets the width at the end of the segment from a vertex.</summary>
        /// <param name="index">The vertex.</param>
        /// <param name="endWidth">The width.</param>
        public void SetEndWidthAt(int index, double endWidth)
        {
            Vertex(index);
            Change<DxfPolyline>(line => line.SetEndWidthAt(index, endWidth));
        }

        /// <summary>Puts a vertex in before another, or last.</summary>
        /// <param name="index">Where it goes, from 0 to <see cref="NumberOfVertices"/>.</param>
        /// <param name="pt">The point of the polyline's plane.</param>
        /// <param name="bulge">The bulge of the segment from it.</param>
        /// <param name="startWidth">The width at its start; below 0 is 0.</param>
        /// <param name="endWidth">The width at its end; below 0 is 0.</param>
        /// <exception cref="Runtime.Exception">eInvalidIndex outside the vertices.</exception>
        public void AddVertexAt(int index, Point2d pt, double bulge, double startWidth, double endWidth)
        {
            if (index < 0 || index > Own.NumberOfVertices)
            {
                throw new Exception(ErrorStatus.InvalidIndex);
            }

            Change<DxfPolyline>(line =>
                line.AddVertexAt(index, Wrapping.To(pt), bulge, Math.Max(startWidth, 0.0), Math.Max(endWidth, 0.0))
            );
        }

        /// <summary>Takes a vertex out; the last one stays.</summary>
        /// <param name="index">The vertex.</param>
        /// <exception cref="Runtime.Exception">
        /// eDegenerateGeometry for a polyline of one vertex or none, eInvalidIndex for no such vertex.
        /// </exception>
        public void RemoveVertexAt(int index)
        {
            int count = Own.NumberOfVertices;

            if (count < 2)
            {
                throw new Exception(ErrorStatus.DegenerateGeometry);
            }

            Vertex(index);

            // The library's own keeps two vertices at least, so the one that stays is written anew.
            Change<DxfPolyline>(line =>
            {
                if (count == 2)
                {
                    Rewrite(line, 1 - index, true);
                }
                else
                {
                    line.RemoveVertexAt(index);
                }
            });
        }

        /// <summary>
        /// Takes every vertex out, as AutoCAD 2021 does whatever it is told to keep. A polyline of 3 vertices reset with
        /// <c>Reset(true, 2)</c> has none.
        /// </summary>
        /// <param name="reuse">
        /// True to keep what the polyline is beside its vertices: closed, elevation, normal, thickness, linetype generation and
        /// constant width; false to take them back to a new polyline's. Layer and colour stay either way.
        /// </param>
        /// <param name="vertices">Not used.</param>
        public void Reset(bool reuse, int vertices) => Change<DxfPolyline>(line => Rewrite(line, -1, reuse));

        /// <summary>Does nothing: the vertices are kept without room to spare.</summary>
        public void MinimizeMemory() => RequireWrite();

        /// <summary>Does nothing: there is no room to make ahead.</summary>
        public void MaximizeMemory() => RequireWrite();

        /// <summary>Gets what the segment from a vertex is.</summary>
        /// <param name="index">The vertex.</param>
        /// <returns>
        /// A line or an arc; <see cref="SegmentType.Coincident"/> for two vertices at one place,
        /// <see cref="SegmentType.Point"/> for the last vertex of an open polyline, <see cref="SegmentType.Empty"/> where
        /// there is no vertex.
        /// </returns>
        public SegmentType GetSegmentType(int index)
        {
            DxfPolyline line = Own;
            int count = line.NumberOfVertices;

            if (index < 0 || index >= count)
            {
                return SegmentType.Empty;
            }

            if (index == count - 1 && !line.Closed)
            {
                return SegmentType.Point;
            }

            if (line.GetPoint2dAt(index).DistanceTo(line.GetPoint2dAt((index + 1) % count)) <= 1e-10)
            {
                return SegmentType.Coincident;
            }

            return line.GetBulgeAt(index) == 0.0 ? SegmentType.Line : SegmentType.Arc;
        }

        /// <summary>Gets the chord of the segment from a vertex, in the world.</summary>
        /// <param name="index">The vertex.</param>
        /// <returns>The line from the vertex to the next.</returns>
        /// <exception cref="Runtime.Exception">eInvalidIndex for no such segment.</exception>
        public LineSegment3d GetLineSegmentAt(int index)
        {
            int next = Segment(index);
            return new LineSegment3d(GetPoint3dAt(index), GetPoint3dAt(next));
        }

        /// <summary>Gets the chord of the segment from a vertex, in the polyline's plane.</summary>
        /// <param name="index">The vertex.</param>
        /// <returns>The line.</returns>
        /// <exception cref="Runtime.Exception">eInvalidIndex for no such segment.</exception>
        public LineSegment2d GetLineSegment2dAt(int index)
        {
            int next = Segment(index);
            return new LineSegment2d(GetPoint2dAt(index), GetPoint2dAt(next));
        }

        /// <summary>
        /// Gets the arc of the segment from a vertex, in the world: angles from 0 at the vertex, counter-clockwise about
        /// the normal of the arc, which is against the polyline's for a bulge below 0.
        /// </summary>
        /// <param name="index">The vertex.</param>
        /// <returns>The arc.</returns>
        /// <exception cref="Runtime.Exception">eInvalidInput for a segment that is not an arc.</exception>
        public CircularArc3d GetArcSegmentAt(int index)
        {
            if (GetSegmentType(index) != SegmentType.Arc)
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }

            (Point3d centre, double radius, Vector3d up, Vector3d reference, double sweep) = ArcAt(index);
            return new CircularArc3d(centre, up, reference, radius, 0.0, sweep);
        }

        /// <summary>Gets the arc of the segment from a vertex, in the polyline's plane.</summary>
        /// <param name="index">The vertex.</param>
        /// <returns>The arc, clockwise for a bulge below 0.</returns>
        /// <exception cref="Runtime.Exception">eInvalidIndex for no such segment, eInvalidInput for one that is not an arc.</exception>
        public CircularArc2d GetArcSegment2dAt(int index)
        {
            int next = Segment(index);

            if (GetSegmentType(index) != SegmentType.Arc)
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }

            Point2d a = GetPoint2dAt(index);
            Point2d b = GetPoint2dAt(next);
            double bulge = GetBulgeAt(index);
            Vector2d chord = b - a;
            double length = chord.Length;
            double sweep = 4.0 * Math.Atan(Math.Abs(bulge));
            double radius = length * (1.0 + (bulge * bulge)) / (4.0 * Math.Abs(bulge));

            // From the middle of the chord to the centre: to the left of the way for a bulge between 0 and 1.
            double aside = (1.0 - (bulge * bulge)) / (4.0 * bulge);
            var centre = new Point2d(
                a.X + (chord.X / 2.0) - (chord.Y * aside),
                a.Y + (chord.Y / 2.0) + (chord.X * aside)
            );
            return new CircularArc2d(centre, radius, 0.0, sweep, (a - centre).GetNormal(), bulge < 0.0);
        }

        /// <summary>Gets whether a point of the polyline's plane lies on the segment from a vertex.</summary>
        /// <param name="index">The vertex.</param>
        /// <param name="pt2d">The point.</param>
        /// <param name="value">Not used, as AutoCAD answers without it.</param>
        /// <returns>True where it does.</returns>
        public virtual bool OnSegmentAt(int index, Point2d pt2d, double value)
        {
            DxfPolyline line = Own;
            int count = line.NumberOfVertices;

            if (index < 0 || index >= (line.Closed ? count : count - 1))
            {
                return false;
            }

            return Wrapping.Made(() => line.OnSegmentAt(index, Wrapping.To(pt2d), value));
        }

        /// <summary>
        /// Takes the shape of a 2D polyline, its vertices, widths and height.
        /// </summary>
        /// <param name="entity">The 2D polyline.</param>
        /// <param name="transferId">Whether the polyline takes the other's place in its drawing.</param>
        /// <exception cref="Runtime.Exception">
        /// eIllegalEntityType for another kind, eInvalidContext for a transfer of an object a transaction holds.
        /// </exception>
        public void ConvertFrom(Entity entity, bool transferId)
        {
            ArgumentNullException.ThrowIfNull(entity);

            if (entity.Dxf is not DxfPolyline2d from)
            {
                throw new Exception(ErrorStatus.IllegalEntityType);
            }

            if (transferId && entity.IsTransactionResident)
            {
                throw new Exception(ErrorStatus.InvalidContext);
            }

            Change<DxfPolyline>(line => line.ConvertFrom(from, false));
            KeepsAll();

            if (transferId && entity.Database != null)
            {
                entity.HandOverTo(this, true, true);
            }
        }

        /// <summary>Gets a 2D polyline of the same shape.</summary>
        /// <param name="transferId">Whether it takes this one's place in the drawing.</param>
        /// <returns>The 2D polyline.</returns>
        /// <exception cref="Runtime.Exception">eInvalidContext for a transfer of an object a transaction holds.</exception>
        public Polyline2d ConvertTo(bool transferId)
        {
            if (transferId && IsTransactionResident)
            {
                throw new Exception(ErrorStatus.InvalidContext);
            }

            var made = (Polyline2d)Detached(Wrapping.Made(() => Own.ConvertTo(false)));

            if (transferId && Database != null)
            {
                HandOverTo(made, true, true);
            }

            return made;
        }

        // Writes the polyline anew with one of its vertices, or none (-1), by way of a 2D polyline of them: the library
        // converts one of any number of vertices, where its own editing keeps two.
        private static void Rewrite(DxfPolyline line, int kept, bool shape)
        {
            var other = new DxfPolyline2d();
            other.SetPropertiesFrom(line);

            if (shape)
            {
                int count = line.NumberOfVertices;
                double width = count > 0 ? line.GetStartWidthAt(0) : 0.0;

                for (int i = 1; i < count && width > 0.0; i++)
                {
                    width = line.GetStartWidthAt(i) == width && line.GetEndWidthAt(i) == width ? width : 0.0;
                }

                other.Closed = line.Closed;
                other.Normal = line.Normal;
                other.Elevation = line.Elevation;
                other.Thickness = line.Thickness;
                other.LinetypeGenerationOn = line.Plinegen;

                if (width > 0.0)
                {
                    other.DefaultStartWidth = width;
                    other.DefaultEndWidth = width;
                }
            }

            if (kept >= 0)
            {
                GeoPoint2 point = line.GetPoint2dAt(kept);
                other.NonDBAppendVertex(
                    new DxfVertex2d(
                        new GeoPoint3(point.X, point.Y, line.Elevation),
                        line.GetBulgeAt(kept),
                        line.GetStartWidthAt(kept),
                        line.GetEndWidthAt(kept),
                        0.0
                    )
                );
            }

            line.ConvertFrom(other, false);
        }

        // A vertex there is.
        private int Vertex(int index) => Vertex(Own, index);

        private static int Vertex(DxfPolyline line, int index) =>
            index >= 0 && index < line.NumberOfVertices ? index : throw new Exception(ErrorStatus.InvalidIndex);

        // The vertex a segment from a vertex ends at.
        private int Segment(int index)
        {
            DxfPolyline line = Own;
            int count = line.NumberOfVertices;
            return index >= 0 && index < (line.Closed ? count : count - 1)
                ? (index + 1) % count
                : throw new Exception(ErrorStatus.InvalidIndex);
        }

        // The arc of a segment in the world: its centre, radius, the normal it turns left about, the way to its start and
        // its angle.
        private (Point3d Centre, double Radius, Vector3d Up, Vector3d Reference, double Sweep) ArcAt(int index)
        {
            Point3d a = GetPoint3dAt(index);
            Point3d b = GetPoint3dAt((index + 1) % NumberOfVertices);
            double bulge = GetBulgeAt(index);
            Vector3d up = Normal.GetNormal();

            if (bulge < 0.0)
            {
                up = -up;
                bulge = -bulge;
            }

            Vector3d chord = b - a;
            double length = chord.Length;
            double aside = (1.0 - (bulge * bulge)) / (4.0 * bulge);
            Point3d centre = a + (chord * 0.5) + (up.CrossProduct(chord) * aside);
            double radius = length * (1.0 + (bulge * bulge)) / (4.0 * bulge);
            return (centre, radius, up, (a - centre).GetNormal(), 4.0 * Math.Atan(bulge));
        }
    }
}
