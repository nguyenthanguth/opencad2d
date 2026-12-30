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
using Point2d = OpenCAD2D.Geometry.Point2d;
using Point3d = OpenCAD2D.Geometry.Point3d;
using Vector2d = OpenCAD2D.Geometry.Vector2d;
using Vector3d = OpenCAD2D.Geometry.Vector3d;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>
    /// A flat area bounded by closed loops of curves, holes included, as AutoCAD's <c>Region</c>: a box 100 by 100 with a box
    /// 20 by 20 taken out has area 9600 and perimeter 480. It has no subentities and no boundary representation here.
    /// </summary>
    public class Region : Entity
    {
        // What the region keeps beside its ACIS data: whether a boolean left it with nothing, and how often it was changed.
        private sealed class State
        {
            internal bool Empty;
            internal int Changes = 1;
        }

        private static readonly ConditionalWeakTable<DxfEntity, State> States =
            new ConditionalWeakTable<DxfEntity, State>();

        // A region is made of the data of a drawing's version; one appended to an older drawing is turned into its own.
        private static readonly Lazy<DxfDatabase> Current = new Lazy<DxfDatabase>(() => new DxfDatabase("AC1032"));

        /// <summary>Makes a region of nothing, in no drawing: <see cref="IsNull"/> is true of it.</summary>
        public Region()
            : base(Blank())
        {
            State state = States.GetOrCreateValue((DxfEntity)Dxf);
            state.Empty = true;
            state.Changes = 0;
        }

        private Region(DxfRegionShape shape)
            : base(DxfUnknownEntity.CreateRegion(shape, Current.Value)) { }

        internal Region(Database database, ulong handle)
            : base(database, handle) { }

        private DxfUnknownEntity Own => (DxfUnknownEntity)Dxf;

        private State Kept => States.GetOrCreateValue(Own);

        /// <summary>
        /// Gets whether the region holds nothing, as the other region of a boolean does afterwards. One that was in a drawing
        /// is erased from it, where AutoCAD 2021 keeps an empty REGION.
        /// </summary>
        public virtual bool IsNull => Kept.Empty && (Home == null || IsErased);

        /// <summary>Gets the area, its holes taken away; 0 for a region of nothing.</summary>
        public virtual double Area => IsNull ? 0.0 : Shape().Area;

        /// <summary>Gets the length of all its loops; 0 for a region of nothing.</summary>
        public virtual double Perimeter => IsNull ? 0.0 : Shape().Perimeter;

        /// <summary>Gets the normal of the region's plane; the Z axis for a region of nothing.</summary>
        public virtual Vector3d Normal => IsNull ? Vector3d.ZAxis : Wrapping.From(Shape().Normal).GetNormal();

        /// <summary>
        /// Gets how often the region has been changed in this session: 0 for a region of nothing just made, 1 for one made of
        /// curves or read from a drawing, one more for each boolean and each transformation.
        /// </summary>
        public virtual int NumChanges => Kept.Changes;

        /// <summary>Gets whether the drawing of the region may be kept for the next time: true.</summary>
        public virtual bool UsesGraphicsCache => true;

        /// <summary>
        /// Gets the box the region fills; a box from 1E20 back to -1E20, which holds nothing, for a region of nothing.
        /// </summary>
        public override Extents3d GeometricExtents => Asked(() => IsNull ? new Extents3d() : base.GeometricExtents);

        /// <summary>Gets the plane of the region, at a point of its first loop.</summary>
        /// <returns>The plane; the XY plane for a region of nothing.</returns>
        public override Plane GetPlane() =>
            IsNull
                ? new Plane(Point3d.Origin, Vector3d.ZAxis)
                : new Plane(Wrapping.From(Shape().Loops[0].Curves[0].StartPoint), Normal);

        /// <summary>
        /// Makes a region of every closed loop some curves make, as AutoCAD 2021's REGION command finds them: a circle, a
        /// closed polyline or spline alone, and lines, arcs and open polylines that meet end to end. Curves that close nothing
        /// are passed over, a loop inside another is a region of its own, and the last curve's region comes first.
        /// </summary>
        /// <param name="curveSegments">The curves, in a drawing or in none.</param>
        /// <returns>The regions, in no drawing.</returns>
        /// <exception cref="Runtime.Exception">eInvalidInput where nothing closes.</exception>
        public static DBObjectCollection CreateFromCurves(DBObjectCollection curveSegments)
        {
            ArgumentNullException.ThrowIfNull(curveSegments);
            var entities = new List<DxfEntity>();

            foreach (DBObject item in curveSegments)
            {
                entities.Add(item?.Dxf as DxfEntity ?? throw new Exception(ErrorStatus.InvalidInput));
            }

            // AutoCAD 2021 leaves curves 0.001 apart open: they meet far closer than the drawing's own tolerance.
            var tolerance = new GeometryHelper.Tolerance(1e-6, GeometryHelper.Tolerance.Default.EqualVector);
            List<List<DxfCurve>> loops = null;
            Refusals.Run(() => loops = CadCommands.RegionLoops(entities, tolerance, out _, out _, out _, out _));
            var shapes = new List<DxfRegionShape>();

            foreach (List<DxfCurve> loop in loops)
            {
                try
                {
                    shapes.Add(CadCommands.TracedShape(CadCommands.ExpandForRegion(loop), null, tolerance));
                }
                catch (ArgumentException)
                {
                    // A loop out of one plane, or one that crosses itself, makes no region.
                }
            }

            if (shapes.Count == 0)
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }

            var made = new DBObjectCollection();

            for (int i = shapes.Count - 1; i >= 0; i--)
            {
                DxfRegionShape shape = shapes[i];
                Region region = null;
                Refusals.Run(() => region = new Region(shape));
                made.Add(region);
            }

            return made;
        }

        /// <summary>
        /// Unites this region with another, takes the other from it, or keeps what the two share; the other is left with
        /// nothing. One that was in a drawing and holds nothing afterwards is erased from it. Both are open for write.
        /// </summary>
        /// <param name="operation">Which of the three.</param>
        /// <param name="otherRegion">The other region, in the same plane.</param>
        /// <exception cref="Runtime.Exception">
        /// eNonCoplanarGeometry for regions of two planes and eGeneralModelingFailure for a region with itself; both keep
        /// what they have then, where AutoCAD 2021 leaves them with nothing.
        /// </exception>
        public virtual void BooleanOperation(BooleanOperationType operation, Region otherRegion)
        {
            if (otherRegion == null)
            {
                throw new NullReferenceException();
            }

            RequireWrite();
            otherRegion.RequireWrite();

            if (ReferenceEquals(otherRegion.Dxf, Dxf))
            {
                throw new Exception(ErrorStatus.GeneralModelingFailure);
            }

            DxfRegionShape mine = IsNull ? null : Shape();
            DxfRegionShape theirs = otherRegion.IsNull ? null : otherRegion.Shape();
            DxfRegionShape answer = Combined(operation, mine, theirs);

            if (answer == null)
            {
                Empty();
            }
            else if (!ReferenceEquals(answer, mine))
            {
                // One a boolean left with nothing is used again, as AutoCAD 2021's empty region is: it was erased here.
                if (Home != null && Kept.Empty && IsErased)
                {
                    Erase(false);
                }

                Change<DxfUnknownEntity>(e => e.SetRegionShape(answer));
                Kept.Empty = false;
            }

            Kept.Changes++;
            otherRegion.Empty();
            otherRegion.Kept.Changes++;
        }

        // The shape a boolean leaves; null for nothing. A region of nothing adds nothing and takes nothing away.
        private static DxfRegionShape Combined(
            BooleanOperationType operation,
            DxfRegionShape mine,
            DxfRegionShape theirs
        )
        {
            if (operation < BooleanOperationType.BoolUnite || operation > BooleanOperationType.BoolSubtract)
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }

            if (mine == null || theirs == null)
            {
                return operation switch
                {
                    BooleanOperationType.BoolUnite => mine ?? theirs,
                    BooleanOperationType.BoolSubtract => mine,
                    _ => null,
                };
            }

            GeometryHelper.Tolerance tolerance = GeometryHelper.Tolerance.Default;

            if (!mine.IsCoplanarWith(theirs, tolerance))
            {
                throw new Exception(ErrorStatus.NonCoplanarGeometry);
            }

            try
            {
                return operation switch
                {
                    BooleanOperationType.BoolUnite => DxfRegionShape.Unite(new[] { mine, theirs }, tolerance),
                    BooleanOperationType.BoolSubtract => DxfRegionShape.Subtract(
                        new[] { mine },
                        new[] { theirs },
                        tolerance
                    ),
                    _ => DxfRegionShape.Intersect(new[] { mine, theirs }, tolerance),
                };
            }
            catch (ArgumentException failed)
            {
                throw new Exception(ErrorStatus.GeneralModelingFailure, failed.Message);
            }
        }

        // Leaves the region with nothing: one in a drawing is erased, as the library has no empty region to write.
        private void Empty()
        {
            if (Home != null && !IsErased)
            {
                Erase(true);
            }

            Kept.Empty = true;
        }

        /// <summary>
        /// Gets the area properties of the region in a frame of its own plane: the square from (10, 20) to (40, 60) has its
        /// centroid at (25, 40) in the world, and at (15, 20) from the point (10, 20, 0).
        /// </summary>
        /// <param name="origin">The frame's origin, on the plane.</param>
        /// <param name="xAxis">Its X axis, a unit vector of the plane.</param>
        /// <param name="yAxis">Its Y axis, a unit vector of the plane square to X, on either side of it.</param>
        /// <returns>The properties; all nought for a region of nothing.</returns>
        /// <exception cref="Runtime.Exception">eInvalidInput for a frame that is not one of the plane.</exception>
        public virtual RegionAreaProperties AreaProperties(ref Point3d origin, ref Vector3d xAxis, ref Vector3d yAxis)
        {
            if (IsNull)
            {
                return RegionAreaProperties.OfNothing;
            }

            DxfRegionShape shape = Shape();
            Vector3d normal = Wrapping.From(shape.Normal).GetNormal();
            Point3d on = Wrapping.From(shape.Loops[0].Curves[0].StartPoint);
            double close = GeometryHelper.Tolerance.Default.EqualPoint;

            if (
                Math.Abs(xAxis.Length - 1.0) > close
                || Math.Abs(yAxis.Length - 1.0) > close
                || Math.Abs(xAxis.DotProduct(yAxis)) > close
                || Math.Abs(xAxis.DotProduct(normal)) > close
                || Math.Abs(yAxis.DotProduct(normal)) > close
                || Math.Abs((origin - on).DotProduct(normal)) > close
            )
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }

            // The region is carried into the frame, where the library's integrals over the XY plane are the answer.
            Vector3d from = origin - Point3d.Origin;
            var rows = new double[4, 4];
            Vector3d[] axes = { xAxis, yAxis, xAxis.CrossProduct(yAxis) };

            for (int i = 0; i < 3; i++)
            {
                rows[i, 0] = axes[i].X;
                rows[i, 1] = axes[i].Y;
                rows[i, 2] = axes[i].Z;
                rows[i, 3] = -axes[i].DotProduct(from);
            }

            rows[3, 3] = 1.0;
            DxfEntity own = Own;
            CadMassProperties found = null;
            Refusals.Run(() =>
            {
                var carried = (DxfUnknownEntity)own.GetTransformedCopy(new GeoTransform3(rows));
                found = CadMassProperties.Of(new[] { carried.GetRegionShape() });
            });

            return found == null ? RegionAreaProperties.OfNothing : new RegionAreaProperties(found);
        }

        // The library writes a region's data for one version of drawings: it is made again for the one it is appended to.
        internal void MadeFor(DxfDatabase drawing)
        {
            if (Home != null)
            {
                return;
            }

            DxfUnknownEntity old = Own;
            State state = Kept;
            Refusals.Run(() =>
            {
                DxfUnknownEntity made = DxfUnknownEntity.CreateRegion(Shape(), drawing);
                made.SetPropertiesFrom(old);
                made.Visible = old.Visible;
                made.Transparency = old.Transparency;
                made.XData = old.XData;
                States.AddOrUpdate(made, state);
                Remake(made);
            });
        }

        private DxfRegionShape Shape() =>
            Own.GetRegionShape()
            ?? throw new Exception(ErrorStatus.NotApplicable, "The region's data is not one of flat faces.");

        private protected override void Transformed(Matrix3d by) => Kept.Changes++;

        private protected override DBObject AsCopied(DBObject copy)
        {
            if (Kept.Empty && copy is Region region)
            {
                region.Kept.Empty = true;
            }

            return copy;
        }

        // The data of a region of nothing: a square that is never read, so that it is an entity like another.
        private static DxfUnknownEntity Blank()
        {
            var square = new GeoPoint3[]
            {
                new GeoPoint3(0.0, 0.0, 0.0),
                new GeoPoint3(1.0, 0.0, 0.0),
                new GeoPoint3(1.0, 1.0, 0.0),
                new GeoPoint3(0.0, 1.0, 0.0),
            };
            var sides = Enumerable.Range(0, 4).Select(i => (DxfCurve)new DxfLine(square[i], square[(i + 1) % 4]));
            return DxfUnknownEntity.CreateRegion(
                DxfRegionShape.Create(sides, null, GeometryHelper.Tolerance.Default),
                Current.Value
            );
        }
    }

    /// <summary>
    /// The area, centroid and moments of a region in a frame, as AutoCAD's <c>RegionAreaProperties</c>.
    /// </summary>
    public struct RegionAreaProperties
    {
        private readonly Vector2d _first;
        private readonly Vector2d _second;

        internal RegionAreaProperties(CadMassProperties found)
        {
            Area = found.Area;
            Perimeter = found.Perimeter;
            Extents = new Extents2d(found.BoxMin.X, found.BoxMin.Y, found.BoxMax.X, found.BoxMax.Y);
            Centroid = new Point2d(found.Centroid.X, found.Centroid.Y);
            MomentsOfInertia = new Vector2d(found.MomentX, found.MomentY);
            ProductOfInertia = found.ProductXY;
            RadiiOfGyration = new Vector2d(found.RadiusX, found.RadiusY);
            PrincipalMoments = new Vector2d(found.PrincipalI, found.PrincipalJ);
            _first = new Vector2d(found.DirectionI.X, found.DirectionI.Y);
            _second = new Vector2d(found.DirectionJ.X, found.DirectionJ.Y);
        }

        private RegionAreaProperties(Vector2d first, Vector2d second)
            : this()
        {
            _first = first;
            _second = second;
        }

        internal static RegionAreaProperties OfNothing => new(Vector2d.XAxis, Vector2d.YAxis);

        /// <summary>Gets the area.</summary>
        public double Area { get; }

        /// <summary>Gets the length of all the loops.</summary>
        public double Perimeter { get; }

        /// <summary>Gets the box of the region in the frame.</summary>
        public Extents2d Extents { get; }

        /// <summary>Gets the centre of the area.</summary>
        public Point2d Centroid { get; }

        /// <summary>Gets the moments of inertia about the frame's X and Y axes.</summary>
        public Vector2d MomentsOfInertia { get; }

        /// <summary>Gets the product of inertia: the integral of x times y with the sign changed.</summary>
        public double ProductOfInertia { get; }

        /// <summary>Gets the radii of gyration about the frame's X and Y axes.</summary>
        public Vector2d RadiiOfGyration { get; }

        /// <summary>Gets the principal moments about the centroid.</summary>
        public Vector2d PrincipalMoments { get; }

        /// <summary>Gets the direction of a principal axis.</summary>
        /// <param name="c">0 or 1; AutoCAD 2021 writes <c>properties[0]</c> and <c>properties[1]</c>.</param>
        [IndexerName("PrincipalAxes")]
        public Vector2d this[int c] =>
            c == 0 ? _first
            : c == 1 ? _second
            : throw new Exception(ErrorStatus.InvalidIndex);
    }
}
