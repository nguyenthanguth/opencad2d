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
    /// The group of the geometric constraints of a space, as AutoCAD's <c>Assoc2dConstraintGroup</c>. A constraint added
    /// moves nothing until <see cref="AssocManager.EvaluateTopLevelNetwork"/>, as in AutoCAD 2021; the solve is OpenCAD2D's
    /// own. A line (0, 0) to (100, 10) made horizontal and evaluated keeps its end and starts at (-0.4988, 10).
    /// </summary>
    public partial class Assoc2dConstraintGroup : DBObject
    {
        // What AutoCAD 2021 throws for a constraint the ones there are do not let in.
        private const ErrorStatus Conflicting = (ErrorStatus)20082;

        // A record that stands for every group in no drawing: its data is never read.
        private static readonly Lazy<DxfDBObject> Placeholder = new(() =>
        {
            return CadConstraintStore.MakeGroup(new DxfDatabase("AC1032"));
        });

        /// <summary>Makes a group in no drawing: <see cref="Database.AddDBObject"/> puts it in one.</summary>
        /// <param name="plane">The plane of the constraints: the XY plane of the world.</param>
        /// <exception cref="Runtime.Exception">eNotImplementedYet for another plane.</exception>
        public Assoc2dConstraintGroup(Plane plane)
            : base(Placeholder.Value)
        {
            RequireWorldPlane(plane);
        }

        private static void RequireWorldPlane(Plane plane)
        {
            ArgumentNullException.ThrowIfNull(plane);

            if (
                !plane.Normal.IsCodirectionalTo(Vector3d.ZAxis)
                || Math.Abs(plane.PointOnPlane.Z) > Tolerance.Global.EqualPoint
            )
            {
                throw new Exception(ErrorStatus.NotImplementedYet, "Constraints are kept in the XY plane alone.");
            }
        }

        internal Assoc2dConstraintGroup(Database database, ulong handle)
            : base(database, handle) { }

        /// <summary>Gets the plane of the constraints.</summary>
        /// <exception cref="Runtime.Exception">eNotImplementedYet for another plane than the XY plane of the world.</exception>
        public Plane WorkPlane
        {
            get => new(Point3d.Origin, Vector3d.ZAxis);
            set
            {
                RequireWrite();
                RequireWorldPlane(value);
            }
        }

        /// <summary>
        /// Gets the objects and the points of them the group holds: those a constraint is on, and those added since.
        /// </summary>
        public ConstrainedGeometry[] ConstrainedGeometries
        {
            get
            {
                List<CadConstraintNode> nodes = Nodes();
                var made = nodes.Where(n => n.Ref != null).Select(n => Geometry(n, nodes)).ToList();
                made.AddRange(
                    Added().Where(r => !nodes.Any(n => r.Equals(n.Ref))).Select(r => Geometry(Pending(r), nodes))
                );
                return made.ToArray();
            }
        }

        /// <summary>
        /// Gets the constraints, those the group makes to hold an object's points among them
        /// (<see cref="GeometricalConstraint.IsImplied"/>).
        /// </summary>
        public GeometricalConstraint[] Constraints
        {
            get
            {
                List<CadConstraintNode> nodes = Nodes();
                return nodes
                    .Where(n => !n.Class.StartsWith("AcConstrained", StringComparison.Ordinal))
                    .Select(n => Constraint(n, nodes))
                    .Where(c => c != null)
                    .ToArray();
            }
        }

        /// <summary>Takes an object, by the path of its edge, into the group.</summary>
        /// <param name="subentPath">The edge.</param>
        /// <returns>The object as the group holds it.</returns>
        /// <exception cref="Runtime.Exception">
        /// eAlreadyInGroup for one the group holds; eInvalidInput for no edge of an object; eOnLockedLayer, which AutoCAD
        /// 2021 takes; eNotImplementedYet for an object of another space or one constraints are not tied to.
        /// </exception>
        public ConstrainedGeometry AddConstrainedGeometry(FullSubentityPath subentPath)
        {
            RequireWrite();
            (DxfEntity entity, CadRef reference) = Referred(subentPath);

            // A point is held with its object: it is asked for, not added.
            if (reference.IsPoint)
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }

            if (Home.IsLocked(entity.Layer))
            {
                throw new Exception(ErrorStatus.OnLockedLayer);
            }

            // The constraints are not read here: that is the work of putting one on, and 500 objects are taken one by one.
            CadSpace space = Home.SpaceOfGroup(Dxf)
                ?? throw new Exception(ErrorStatus.NotInDatabase, "The group is in no network of a space.");

            if (!ReferenceEquals(entity.Owner, space.Block) || CadConstraintShapes.Of(entity) == null)
            {
                throw new Exception(
                    ErrorStatus.NotImplementedYet,
                    "A constraint is on a line, circle, arc or polyline in the XY plane of the group's space."
                );
            }

            // An object the group holds nothing of has no dependency of it: the group need not be read.
            List<CadConstraintNode> nodes = Home.IsTiedTo(entity, Dxf) ? Nodes() : new List<CadConstraintNode>();

            if (Added().Contains(reference) || nodes.Any(n => reference.Equals(n.Ref)))
            {
                throw new Exception(ErrorStatus.AlreadyInGroup);
            }

            Home.AddGeometry(Number, reference);
            return Geometry(Pending(reference), nodes);
        }

        /// <summary>Finds an object, or a point of an object, the group holds.</summary>
        /// <param name="subentPath">The edge or the vertex.</param>
        /// <param name="createArcLineMid">Ignored: the middle of a line or an arc is made when a constraint takes it.</param>
        /// <returns>It.</returns>
        /// <exception cref="Runtime.Exception">eNotApplicable where the group does not hold the object.</exception>
        public ConstrainedGeometry GetConstrainedGeometry(FullSubentityPath subentPath, bool createArcLineMid)
        {
            (_, CadRef reference) = Referred(subentPath);
            List<CadConstraintNode> nodes = Nodes();
            CadConstraintNode found = nodes.Find(n => reference.Equals(n.Ref));

            if (found != null)
            {
                return Geometry(found, nodes);
            }

            if (!Added().Any(r => r.SameObject(reference)))
            {
                throw new Exception(ErrorStatus.NotApplicable);
            }

            return Geometry(Pending(reference), nodes);
        }

        /// <summary>Adds a constraint on the edges and vertices of paths whose objects the group holds.</summary>
        /// <param name="type">The kind.</param>
        /// <param name="paths">What it ties.</param>
        /// <returns>The constraint.</returns>
        /// <exception cref="Runtime.Exception">
        /// eInvalidInput for an object the group does not hold, or as the other overload.
        /// </exception>
        public GeometricalConstraint AddGeometricalConstraint(
            GeometricalConstraint.ConstraintType type,
            FullSubentityPath[] paths
        )
        {
            ArgumentNullException.ThrowIfNull(paths);
            ConstrainedGeometry[] found;

            try
            {
                found = paths.Select(p => GetConstrainedGeometry(p, true)).ToArray();
            }
            catch (Exception missing) when (missing.ErrorStatus == ErrorStatus.NotApplicable)
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }

            return AddGeometricalConstraint(type, found);
        }

        /// <summary>
        /// Adds a constraint, which moves nothing until the network is evaluated. Horizontal and Vertical take a line or two
        /// points; Coincident two points, or a point and a curve; Parallel, Perpendicular and Collinear two lines; Tangent a
        /// curve and a circle or arc; Concentric two circles or arcs; EqualLength two lines; EqualRadius two circles or arcs;
        /// Symmetric two points or two objects and a line; Fix one. Which object the evaluation moves does not follow the
        /// order of <paramref name="consGeoms"/>: of two lines or points the one added to the group later moves and the other
        /// end of a moved line stays; of two circles or arcs the one added first; a line or a point of one tied to a circle, an
        /// arc, an ellipse or its centre moves to it.
        /// </summary>
        /// <param name="type">The kind.</param>
        /// <param name="consGeoms">What it ties.</param>
        /// <returns>The constraint.</returns>
        /// <exception cref="Runtime.Exception">
        /// eInvalidInput for what the kind does not take; eAlreadyInGroup for a constraint there is; 20082 for one the others
        /// do not let in; eNotImplementedYet for Normal and Smooth.
        /// </exception>
        public GeometricalConstraint AddGeometricalConstraint(
            GeometricalConstraint.ConstraintType type,
            ConstrainedGeometry[] consGeoms
        )
        {
            ArgumentNullException.ThrowIfNull(consGeoms);
            RequireWrite();

            if (consGeoms.Any(g => g == null || g.OwningConstraintGroupId != ObjectId))
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }

            (_, CadConstraints.Work work) = Open();

            foreach (ConstrainedGeometry geometry in consGeoms)
            {
                if (!work.Take(geometry.Ref.Handle))
                {
                    throw new Exception(ErrorStatus.InvalidInput);
                }
            }

            (CadGeoKind kind, CadRef[] refs) = KindOf(
                work,
                type,
                consGeoms.Select(g => CadCommands.NamedForTool(work, g.Ref)).ToArray()
            );

            if (CadCommands.Same(work.Set, kind, refs) != null)
            {
                throw new Exception(ErrorStatus.AlreadyInGroup);
            }

            var constraint = new CadGeoConstraint(kind, refs);
            string why = Home.Constrain(Number, work, constraint);

            // AutoCAD 2021 adds nothing, and says nothing, where fixed objects are asked to stand in a new way.
            if (why is { Length: 0 })
            {
                return null;
            }

            if (why != null)
            {
                throw new Exception(Conflicting, why);
            }

            Home.Pending(Number, kind, refs);
            // What a constraint is on is read from the drawing from here on, which U takes back.
            Home.GeometryWritten(Number, refs);

            // Read from the drawing when first asked: a tool that adds 500 asks nothing of most.
            GeometricalConstraint added = Made(MadeClass(kind));
            added.Group = this;
            added.IsActive = true;
            added.Sought = refs;
            return added;
        }

        // The node of the constraint just written: the last the user made of those that tie these.
        internal GeometricalConstraint Written(CadRef[] refs)
        {
            List<CadConstraintNode> nodes = Nodes();
            CadConstraintNode made = nodes.FindLast(n =>
                !n.Implied
                && n.Ref == null
                && refs.All(r => n.Links.Any(id => r.Equals(nodes.Find(t => t.Id == id)?.Ref)))
            );
            return made == null ? null : Constraint(made, nodes);
        }

        private static string MadeClass(CadGeoKind kind) =>
            kind switch
            {
                CadGeoKind.Coincident => "AcPointCoincidenceConstraint",
                CadGeoKind.PointOnCurve => "AcPointCurveConstraint",
                CadGeoKind.Collinear => "AcColinearConstraint",
                CadGeoKind.Fix => "AcFixedConstraint",
                _ => "Ac" + kind + "Constraint",
            };

        /// <summary>Takes a constraint out; the objects stay where they are.</summary>
        /// <param name="geomConst">The constraint.</param>
        /// <exception cref="Runtime.Exception">
        /// eNotApplicable for one the group made for itself; eInvalidInput for none of the group's.
        /// </exception>
        public void DeleteConstraint(GeometricalConstraint geomConst)
        {
            ArgumentNullException.ThrowIfNull(geomConst);
            RequireWrite();

            if (geomConst.IsImplied)
            {
                throw new Exception(ErrorStatus.NotApplicable);
            }

            (_, CadConstraints.Work work) = Open();
            List<CadConstraintNode> nodes = Nodes();
            CadConstraintNode found = nodes.Find(n => KeyOf(n, nodes) == geomConst.Key);
            CadGeoConstraint gone =
                found == null ? null : work.Set.Geometric.Find(g => g.Source == found.Id.ToString());

            if (gone == null)
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }

            Home.Unconstrain(work, gone);
        }

        // The kind the app solves for a type and what it ties; eInvalidInput for what the type does not take.
        private static (CadGeoKind, CadRef[]) KindOf(
            CadConstraints.Work work,
            GeometricalConstraint.ConstraintType type,
            CadRef[] refs
        )
        {
            bool Line(CadRef r) => CadCommands.IsLineForTool(work, r);
            bool Round(CadRef r) => CadCommands.IsRoundForTool(work, r);
            bool Point(CadRef r) => r.IsPoint && CadConstraintShapes.PointOf(work.Shapes[r.Handle], r) != null;
            bool Two(Func<CadRef, bool> fits) => refs.Length == 2 && refs.All(fits) && !refs[0].Equals(refs[1]);

            CadGeoKind? kind = type switch
            {
                GeometricalConstraint.ConstraintType.Horizontal when refs.Length == 1 && Line(refs[0]) || Two(Point) =>
                    CadGeoKind.Horizontal,
                GeometricalConstraint.ConstraintType.Vertical when refs.Length == 1 && Line(refs[0]) || Two(Point) =>
                    CadGeoKind.Vertical,
                GeometricalConstraint.ConstraintType.Parallel when Two(Line) => CadGeoKind.Parallel,
                GeometricalConstraint.ConstraintType.Perpendicular when Two(Line) => CadGeoKind.Perpendicular,
                GeometricalConstraint.ConstraintType.Collinear when Two(Line) => CadGeoKind.Collinear,
                GeometricalConstraint.ConstraintType.Coincident when Two(Point) => CadGeoKind.Coincident,
                GeometricalConstraint.ConstraintType.Coincident
                    when refs.Length == 2 && refs.Count(Point) == 1 && refs.Any(r => Line(r) || Round(r)) =>
                    CadGeoKind.PointOnCurve,
                GeometricalConstraint.ConstraintType.Concentric when Two(Round) => CadGeoKind.Concentric,
                GeometricalConstraint.ConstraintType.Tangent when Two(r => Line(r) || Round(r)) && refs.Any(Round) =>
                    CadGeoKind.Tangent,
                GeometricalConstraint.ConstraintType.EqualLength when Two(Line) => CadGeoKind.EqualLength,
                GeometricalConstraint.ConstraintType.EqualRadius when Two(Round) => CadGeoKind.EqualRadius,
                GeometricalConstraint.ConstraintType.Symmetric
                    when refs.Length == 3
                        && refs.Distinct().Count() == 3
                        && Line(refs[2])
                        && (refs.Take(2).All(Point) || refs.Take(2).All(Line) || refs.Take(2).All(Round)) =>
                    CadGeoKind.Symmetric,
                GeometricalConstraint.ConstraintType.Fix
                    when refs.Length == 1 && (!refs[0].IsPoint || Point(refs[0])) => CadGeoKind.Fix,
                GeometricalConstraint.ConstraintType.Normal or GeometricalConstraint.ConstraintType.Smooth =>
                    throw new Exception(
                        ErrorStatus.NotImplementedYet,
                        "Normal is not solved, and Smooth is made with GCSMOOTH."
                    ),
                _ => null,
            };

            if (kind == null)
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }

            // A point before the curve it is on.
            if (kind == CadGeoKind.PointOnCurve && !refs[0].IsPoint)
            {
                Array.Reverse(refs);
            }

            return (kind.Value, refs);
        }

        // What tells a constraint of a group from the others: its class and what it ties.
        private static string KeyOf(CadConstraintNode node, List<CadConstraintNode> nodes) =>
            node.Class + ":" + string.Join(",", node.Links.Select(id => nodes.Find(n => n.Id == id)?.Ref?.ToString()));

        // The space whose network lists the group, with its constraints as they are read.
        private (CadSpace, CadConstraints.Work) Open()
        {
            if (Home == null)
            {
                throw new Exception(ErrorStatus.NotInDatabase);
            }

            (CadSpace Space, CadConstraints.Work Work) found = Home.ConstraintsOf(Dxf);

            if (found.Space == null)
            {
                throw new Exception(ErrorStatus.NotInDatabase, "The group is in no network of a space.");
            }

            if (found.Work.Set.Refusal != null)
            {
                throw new Exception(ErrorStatus.NotImplementedYet, found.Work.Set.Refusal);
            }

            return found;
        }

        private (DxfEntity, CadRef) Referred(FullSubentityPath path)
        {
            if (Home == null)
            {
                throw new Exception(ErrorStatus.NotInDatabase);
            }

            ObjectId[] ids = path.GetObjectIds();

            if (ids.Length != 1 || ids[0].IsNull || ids[0].Database != Home)
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }

            if (Home.Find(ids[0].Number) is not DxfEntity { IsErased: false } entity)
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }

            return (
                entity,
                AssocPersSubentityIdPE.RefOf(entity, path.SubentId) ?? throw new Exception(ErrorStatus.InvalidInput)
            );
        }

        // A group in no drawing holds nothing to read or to add to.
        private List<CadConstraintNode> Nodes() =>
            (Home ?? throw new Exception(ErrorStatus.NotInDatabase)).NodesOf(Dxf);

        private IReadOnlyList<CadRef> Added() => Home.GeometryAdded(Number);

        // A node of an object added that no constraint is on yet: it has no number.
        private static CadConstraintNode Pending(CadRef reference) =>
            new()
            {
                Class = null,
                Links = Array.Empty<int>(),
                Ref = reference,
                PointType = reference.Part switch
                {
                    CadPart.End => 1,
                    CadPart.Mid => 2,
                    CadPart.Center => 3,
                    _ => 0,
                },
            };

        internal ConstrainedGeometry Geometry(CadConstraintNode node, List<CadConstraintNode> nodes)
        {
            string cls = node.Class;

            if (cls == null)
            {
                cls = node.Ref.IsPoint ? "AcConstrainedImplicitPoint" : Home.ClassOfConstrained(node.Ref);
            }

            ConstrainedGeometry made = cls switch
            {
                "AcConstrainedBoundedLine" => new ConstrainedBoundedLine(),
                "AcConstrainedCircle" => new ConstrainedCircle(),
                "AcConstrainedArc" => new ConstrainedArc(),
                "AcConstrainedEllipse" => new ConstrainedEllipse(),
                "AcConstrainedBoundedEllipse" => new ConstrainedBoundedEllipse(),
                "AcConstrainedSpline" => new ConstrainedSpline(),
                "AcConstrainedImplicitPoint" => new ConstrainedImplicitPoint(),
                _ => new ConstrainedPoint(),
            };
            made.Group = this;
            made.Take(node, nodes);
            return made;
        }

        private static GeometricalConstraint Made(string cls)
        {
            GeometricalConstraint made = cls switch
            {
                "AcHorizontalConstraint" => new HorizontalConstraint(),
                "AcVerticalConstraint" => new VerticalConstraint(),
                "AcParallelConstraint" => new ParallelConstraint(),
                "AcPerpendicularConstraint" => new PerpendicularConstraint(),
                "AcPointCoincidenceConstraint" => new PointCoincidenceConstraint(),
                "AcPointCurveConstraint" => new PointCurveConstraint(),
                "AcColinearConstraint" => new ColinearConstraint(),
                "AcTangentConstraint" => new TangentConstraint(),
                "AcConcentricConstraint" => new ConcentricConstraint(),
                "AcCenterPointConstraint" => new CenterPointConstraint(),
                "AcEqualRadiusConstraint" => new EqualRadiusConstraint(),
                "AcEqualLengthConstraint" => new EqualLengthConstraint(),
                "AcSymmetricConstraint" => new SymmetricConstraint(),
                "AcFixedConstraint" => new FixedConstraint(),
                "AcMidPointConstraint" => new MidPointConstraint(),
                "AcEqualCurvatureConstraint" => new EqualCurvatureConstraint(),
                "AcG2SmoothConstraint" => new G2SmoothConstraint(),
                "AcDistanceConstraint" => new DistanceConstraint(),
                "AcAngleConstraint" => new AngularConstraint(),
                "Ac3PointAngleConstraint" => new ThreePointAngleConstraint(),
                "AcRadiusDiameterConstraint" => new RadiusDiameterConstraint(),
                _ => null,
            };

            return made;
        }

        internal GeometricalConstraint Constraint(CadConstraintNode node, List<CadConstraintNode> nodes)
        {
            GeometricalConstraint made = Made(node.Class);

            if (made == null)
            {
                return null;
            }

            made.Group = this;
            made.Number = (uint)node.Id;
            made.Key = KeyOf(node, nodes);
            made.IsImplied = node.Implied;
            made.IsActive = node.Active;
            made.Tied = node
                .Links.Select(id => nodes.Find(n => n.Id == id))
                .Where(n => n?.Ref != null)
                .Select(n => Geometry(n, nodes))
                .ToArray();
            return made;
        }
    }

    /// <summary>A thing of a constraint group, as AutoCAD's <c>ConstraintGroupNode</c>: an object or a constraint.</summary>
    public class ConstraintGroupNode : RXObject
    {
        internal ConstraintGroupNode() { }

        internal Assoc2dConstraintGroup Group { get; set; }

        /// <summary>Gets the number of the node in its group; 0 for an object added that no constraint is on yet.</summary>
        public uint NodeId
        {
            get
            {
                if (Number == 0)
                {
                    Resolve();
                }

                return Number;
            }
        }

        internal uint Number { get; set; }

        // Takes the number of a node written since the wrapper was made.
        private protected virtual void Resolve() { }

        /// <summary>Gets the id of the group.</summary>
        public ObjectId OwningConstraintGroupId => Group?.ObjectId ?? ObjectId.Null;
    }

    /// <summary>
    /// An object, or a point of one, a constraint group holds, as AutoCAD's <c>ConstrainedGeometry</c>. Its places are
    /// those the object has now.
    /// </summary>
    public class ConstrainedGeometry : ConstraintGroupNode
    {
        internal ConstrainedGeometry() { }

        internal CadRef Ref { get; private set; }

        private protected List<CadConstraintNode> Snapshot { get; private set; }

        private protected CadConstraintNode Node { get; private set; }

        internal void Take(CadConstraintNode node, List<CadConstraintNode> nodes)
        {
            Node = node;
            Snapshot = nodes;
            Ref = node.Ref;
            Number = (uint)node.Id;
        }

        // An object added takes its number once a constraint has written it.
        private protected override void Resolve()
        {
            List<CadConstraintNode> nodes = Group.Database.NodesOf(Group.Dxf);
            CadConstraintNode found = nodes.Find(n => Ref.Equals(n.Ref));

            if (found != null)
            {
                Take(found, nodes);
            }
        }

        /// <summary>Gets the path to the edge or the vertex.</summary>
        public FullSubentityPath[] FullSubentityPaths
        {
            get
            {
                Database home = Group.Database;
                DxfEntity entity = home.EntityOf(Ref.Handle);
                return new[]
                {
                    new FullSubentityPath(
                        new[] { home.IdOfHandle(Ref.Handle) },
                        AssocPersSubentityIdPE.IdOf(entity, Ref)
                    ),
                };
            }
        }

        /// <summary>Gets the constraints on it, those the group makes for itself among them.</summary>
        public GeometricalConstraint[] ConnectedConstraints =>
            Node
                .Links.Select(id => Snapshot.Find(n => n.Id == id))
                .Where(n => n != null)
                .Select(n => Group.Constraint(n, Snapshot))
                .Where(c => c != null)
                .ToArray();

        // Where a point of the object is now.
        private protected Point3d At(CadPart part)
        {
            CadShape shape = CadConstraintShapes.Of(Group.Database.EntityOf(Ref.Handle));
            return shape != null && CadConstraintShapes.PointOf(shape, Ref.Of(part)) is { } p
                ? new Point3d(p.X, p.Y, 0.0)
                : throw new Exception(ErrorStatus.InvalidInput);
        }

        // The point half way along an arc, or an arc segment.
        private protected Point3d MiddleOfArc()
        {
            CadShape shape = CadConstraintShapes.Of(Group.Database.EntityOf(Ref.Handle));
            return shape != null && CadConstraintShapes.ArcMiddle(shape, Ref.Segment) is { } p
                ? new Point3d(p.X, p.Y, 0.0)
                : throw new Exception(ErrorStatus.InvalidInput);
        }

        private protected double RadiusNow()
        {
            CadShape shape = CadConstraintShapes.Of(Group.Database.EntityOf(Ref.Handle));
            return shape != null && shape.RoundOf(Ref) is { Values.Length: > 2 } round
                ? round.Values[2]
                : throw new Exception(ErrorStatus.InvalidInput);
        }
    }

    /// <summary>A curve a constraint group holds, as AutoCAD's <c>ConstrainedCurve</c>.</summary>
    public class ConstrainedCurve : ConstrainedGeometry
    {
        internal ConstrainedCurve() { }

        /// <summary>Gets the points of the curve the group holds; none before a constraint is on it.</summary>
        public virtual ConstrainedImplicitPoint[] ConstrainedImplicitPoints =>
            Snapshot
                .Where(n => n.Ref != null && n.Ref.IsPoint && n.Ref.SameObject(Ref))
                .Select(n => (ConstrainedImplicitPoint)Group.Geometry(n, Snapshot))
                .ToArray();
    }

    /// <summary>A line a constraint group holds, as AutoCAD's <c>ConstrainedLine</c>.</summary>
    public class ConstrainedLine : ConstrainedCurve
    {
        internal ConstrainedLine() { }
    }

    /// <summary>A line, or a straight segment, a constraint group holds, as AutoCAD's <c>ConstrainedBoundedLine</c>.</summary>
    public class ConstrainedBoundedLine : ConstrainedLine
    {
        internal ConstrainedBoundedLine() { }

        /// <summary>Gets where it starts.</summary>
        public Point3d StartPoint => At(CadPart.Start);

        /// <summary>Gets where it ends.</summary>
        public Point3d EndPoint => At(CadPart.End);

        /// <summary>Gets its middle.</summary>
        public Point3d MidPoint => At(CadPart.Mid);
    }

    /// <summary>A circle a constraint group holds, as AutoCAD's <c>ConstrainedCircle</c>.</summary>
    public class ConstrainedCircle : ConstrainedCurve
    {
        internal ConstrainedCircle() { }

        /// <summary>Gets the centre.</summary>
        public Point3d CenterPoint => At(CadPart.Center);

        /// <summary>Gets the radius.</summary>
        public double Radius => RadiusNow();
    }

    /// <summary>An arc, or an arc segment, a constraint group holds, as AutoCAD's <c>ConstrainedArc</c>.</summary>
    public class ConstrainedArc : ConstrainedCircle
    {
        internal ConstrainedArc() { }

        /// <summary>Gets where it starts.</summary>
        public Point3d StartPoint => At(CadPart.Start);

        /// <summary>Gets where it ends.</summary>
        public Point3d EndPoint => At(CadPart.End);

        /// <summary>Gets the middle of the arc.</summary>
        public Point3d MidPoint => MiddleOfArc();
    }

    /// <summary>An ellipse a constraint group holds, as AutoCAD's <c>ConstrainedEllipse</c>.</summary>
    public class ConstrainedEllipse : ConstrainedCurve
    {
        internal ConstrainedEllipse() { }
    }

    /// <summary>An elliptical arc a constraint group holds, as AutoCAD's <c>ConstrainedBoundedEllipse</c>.</summary>
    public class ConstrainedBoundedEllipse : ConstrainedEllipse
    {
        internal ConstrainedBoundedEllipse() { }
    }

    /// <summary>A spline a constraint group holds, as AutoCAD's <c>ConstrainedSpline</c>.</summary>
    public class ConstrainedSpline : ConstrainedCurve
    {
        internal ConstrainedSpline() { }
    }

    /// <summary>A point a constraint group holds, as AutoCAD's <c>ConstrainedPoint</c>.</summary>
    public class ConstrainedPoint : ConstrainedGeometry
    {
        internal ConstrainedPoint() { }

        /// <summary>Gets where it is.</summary>
        public virtual Point3d Point => At(Ref.Part);
    }

    /// <summary>
    /// A point of an object a constraint group holds, as AutoCAD's <c>ConstrainedImplicitPoint</c>: the start, the end, the
    /// middle or the centre.
    /// </summary>
    public class ConstrainedImplicitPoint : ConstrainedPoint
    {
        internal ConstrainedImplicitPoint() { }

        /// <summary>Gets which point of its object it is.</summary>
        public ImplicitPointType PointType => (ImplicitPointType)Node.PointType;

        /// <summary>Gets the number of the node of its object; 0 before a constraint is on it.</summary>
        public uint ConstrainedCurveId =>
            (uint)(Snapshot.Find(n => n.Ref != null && !n.Ref.IsPoint && n.Ref.SameObject(Ref))?.Id ?? 0);

        /// <summary>Gets -1: the point is told by its type.</summary>
        public int PointIndex => -1;
    }

    /// <summary>A geometric constraint, as AutoCAD's <c>GeometricalConstraint</c>.</summary>
    public partial class GeometricalConstraint : ConstraintGroupNode
    {
        internal GeometricalConstraint() { }

        private string _key;
        private ConstrainedGeometry[] _tied;

        // What the constraint a tool just added ties, until it is read.
        internal CadRef[] Sought { get; set; }

        internal string Key
        {
            get
            {
                Resolve();
                return _key;
            }
            set => _key = value;
        }

        internal ConstrainedGeometry[] Tied
        {
            set => _tied = value;
        }

        private protected override void Resolve()
        {
            if (_key != null || Sought == null || Group.Written(Sought) is not { } found)
            {
                return;
            }

            Number = found.Number;
            _key = found._key;
            _tied = found._tied;
        }

        /// <summary>Gets the objects and points it ties.</summary>
        public virtual ConstrainedGeometry[] ConnectedGeometries
        {
            get
            {
                Resolve();
                return _tied == null ? Array.Empty<ConstrainedGeometry>() : (ConstrainedGeometry[])_tied.Clone();
            }
        }

        /// <summary>Gets whether the group made it for itself: a point held to its object.</summary>
        public bool IsImplied { get; internal set; }

        /// <summary>Gets <see cref="IsImplied"/>.</summary>
        public bool IsInternal => IsImplied;

        /// <summary>Gets whether it is solved.</summary>
        public bool IsActive { get; internal set; }
    }

    /// <summary>Two lines with one direction, as AutoCAD's <c>ParallelConstraint</c>.</summary>
    public class ParallelConstraint : GeometricalConstraint
    {
        internal ParallelConstraint() { }
    }

    /// <summary>Level with the x axis, as AutoCAD's <c>HorizontalConstraint</c>.</summary>
    public class HorizontalConstraint : ParallelConstraint
    {
        internal HorizontalConstraint() { }
    }

    /// <summary>Level with the y axis, as AutoCAD's <c>VerticalConstraint</c>.</summary>
    public class VerticalConstraint : ParallelConstraint
    {
        internal VerticalConstraint() { }
    }

    /// <summary>Two lines at a right angle, as AutoCAD's <c>PerpendicularConstraint</c>.</summary>
    public class PerpendicularConstraint : GeometricalConstraint
    {
        internal PerpendicularConstraint() { }
    }

    /// <summary>Two points on one place, as AutoCAD's <c>PointCoincidenceConstraint</c>.</summary>
    public class PointCoincidenceConstraint : GeometricalConstraint
    {
        internal PointCoincidenceConstraint() { }
    }

    /// <summary>A point on a curve, as AutoCAD's <c>PointCurveConstraint</c>.</summary>
    public class PointCurveConstraint : GeometricalConstraint
    {
        internal PointCurveConstraint() { }
    }

    /// <summary>Two lines on one line, as AutoCAD's <c>ColinearConstraint</c>.</summary>
    public class ColinearConstraint : GeometricalConstraint
    {
        internal ColinearConstraint() { }
    }

    /// <summary>Touching without crossing, as AutoCAD's <c>TangentConstraint</c>.</summary>
    public class TangentConstraint : GeometricalConstraint
    {
        internal TangentConstraint() { }
    }

    /// <summary>About one centre, as AutoCAD's <c>ConcentricConstraint</c>.</summary>
    public class ConcentricConstraint : GeometricalConstraint
    {
        internal ConcentricConstraint() { }
    }

    /// <summary>A centre held to its circle or arc, as AutoCAD's <c>CenterPointConstraint</c>.</summary>
    public class CenterPointConstraint : ConcentricConstraint
    {
        internal CenterPointConstraint() { }
    }

    /// <summary>Two radii alike, as AutoCAD's <c>EqualRadiusConstraint</c>.</summary>
    public class EqualRadiusConstraint : GeometricalConstraint
    {
        internal EqualRadiusConstraint() { }
    }

    /// <summary>Two lengths alike, as AutoCAD's <c>EqualLengthConstraint</c>.</summary>
    public class EqualLengthConstraint : GeometricalConstraint
    {
        internal EqualLengthConstraint() { }
    }

    /// <summary>Mirror images about a line, as AutoCAD's <c>SymmetricConstraint</c>.</summary>
    public class SymmetricConstraint : GeometricalConstraint
    {
        internal SymmetricConstraint() { }
    }

    /// <summary>Held where it is, as AutoCAD's <c>FixedConstraint</c>.</summary>
    public class FixedConstraint : GeometricalConstraint
    {
        internal FixedConstraint() { }
    }

    /// <summary>A point at the middle of a segment, as AutoCAD's <c>MidPointConstraint</c>.</summary>
    public class MidPointConstraint : GeometricalConstraint
    {
        internal MidPointConstraint() { }
    }

    /// <summary>Curvatures alike where curves join, as AutoCAD's <c>EqualCurvatureConstraint</c>.</summary>
    public class EqualCurvatureConstraint : GeometricalConstraint
    {
        internal EqualCurvatureConstraint() { }
    }

    /// <summary>A constraint made of others, as AutoCAD's <c>CompositeConstraint</c>.</summary>
    public class CompositeConstraint : GeometricalConstraint
    {
        internal CompositeConstraint() { }
    }

    /// <summary>A smooth join of curves, as AutoCAD's <c>G2SmoothConstraint</c>.</summary>
    public class G2SmoothConstraint : CompositeConstraint
    {
        internal G2SmoothConstraint() { }
    }

    /// <summary>
    /// A dimensional constraint, as AutoCAD's <c>ExplicitConstraint</c>: read here, made with the DIMCONSTRAINT commands.
    /// Its value and name are its <see cref="AssocVariable"/>'s.
    /// </summary>
    public class ExplicitConstraint : GeometricalConstraint
    {
        internal ExplicitConstraint() { }
    }

    /// <summary>A distance held, as AutoCAD's <c>DistanceConstraint</c>.</summary>
    public partial class DistanceConstraint : ExplicitConstraint
    {
        internal DistanceConstraint() { }
    }

    /// <summary>An angle held, as AutoCAD's <c>AngularConstraint</c>.</summary>
    public partial class AngularConstraint : ExplicitConstraint
    {
        internal AngularConstraint() { }
    }

    /// <summary>An angle of three points held, as AutoCAD's <c>ThreePointAngleConstraint</c>.</summary>
    public class ThreePointAngleConstraint : AngularConstraint
    {
        internal ThreePointAngleConstraint() { }
    }

    /// <summary>A radius or diameter held, as AutoCAD's <c>RadiusDiameterConstraint</c>.</summary>
    public partial class RadiusDiameterConstraint : ExplicitConstraint
    {
        internal RadiusDiameterConstraint() { }
    }
}
