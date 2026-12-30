using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Geometry;
using OpenCAD2D.Hosting;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;
using Matrix3d = OpenCAD2D.Geometry.Matrix3d;
using Plane = OpenCAD2D.Geometry.Plane;
using Point3d = OpenCAD2D.Geometry.Point3d;
using Vector3d = OpenCAD2D.Geometry.Vector3d;

namespace OpenCAD2D.DatabaseServices
{
    public abstract partial class Entity
    {
        /// <summary>Gets or sets the lineweight, hundredths of a millimetre, or by layer, by block or the default.</summary>
        public LineWeight LineWeight
        {
            get => (LineWeight)Shape.LineWeight;
            set
            {
                if (!Enum.IsDefined(value) || value == LineWeight.ByDIPs)
                {
                    throw new Exception(ErrorStatus.OutOfRange);
                }

                Change<DxfEntity>(e => e.LineWeight = (DxfLineWeight)value);
                Set |= Given.LineWeight;
            }
        }

        /// <summary>Gets or sets the linetype by its record's id.</summary>
        public ObjectId LinetypeId
        {
            get => Unset(Given.Linetype) ? ObjectId.Null : Home?.LinetypeId(Shape.Linetype) ?? ObjectId.Null;
            set
            {
                Database drawing = Named(value);

                if (!(drawing.Find(value.Number) is DxfLinetypeTableRecord record))
                {
                    throw new Exception(ErrorStatus.NotThatKindOfClass);
                }

                Change<DxfEntity>(e => e.Linetype = record.Name);
                Set |= Given.Linetype;
            }
        }

        // The drawing of an id a property is given, which is the entity's where it is in one.
        private Database Named(ObjectId value)
        {
            if (value.IsNull)
            {
                throw new Exception(ErrorStatus.NullObjectId);
            }

            Database drawing = Home ?? HostApplicationServices.WorkingDatabase;

            if (drawing != null && !ReferenceEquals(value.Database, drawing))
            {
                throw new Exception(ErrorStatus.WrongDatabase);
            }

            if (value.IsErased)
            {
                throw new Exception(ErrorStatus.WasErased);
            }

            return value.Database;
        }

        /// <summary>
        /// Gets or sets the plot style's name: ByLayer, ByBlock or an entry of the drawing's plot style names, as Normal. A
        /// drawing whose plot styles go by colour has ByLayer and takes no other (ePlotStyleInColorDependentMode).
        /// </summary>
        /// <exception cref="Runtime.Exception">eKeyNotFound for a name the drawing has no plot style of.</exception>
        public string PlotStyleName
        {
            get
            {
                if (Home == null)
                {
                    return string.Empty;
                }

                if (Home.Drawing.PlotStyleMode)
                {
                    return "ByLayer";
                }

                PlotStyleDescriptor held = PlotStyleNameId;
                return held.Type switch
                {
                    PlotStyleNameType.PlotStyleNameByBlock => "ByBlock",
                    PlotStyleNameType.PlotStyleNameById when !held.Id.IsNull => Home.PlotStyleEntry(
                        held.Id,
                        ErrorStatus.KeyNotFound
                    ).Name,
                    _ => "ByLayer",
                };
            }
            set
            {
                Database drawing = Home ?? HostApplicationServices.WorkingDatabase;

                if (drawing?.Drawing.PlotStyleMode != false)
                {
                    throw new Exception(ErrorStatus.PlotStyleInColorDependentMode);
                }

                ArgumentNullException.ThrowIfNull(value);
                PlotStyleNameType type =
                    value.Equals("ByLayer", StringComparison.OrdinalIgnoreCase) ? PlotStyleNameType.PlotStyleNameByLayer
                    : value.Equals("ByBlock", StringComparison.OrdinalIgnoreCase)
                        ? PlotStyleNameType.PlotStyleNameByBlock
                    : PlotStyleNameType.PlotStyleNameById;
                ObjectId id = type == PlotStyleNameType.PlotStyleNameById ? drawing.PlotStyleId(value) : ObjectId.Null;

                if (type == PlotStyleNameType.PlotStyleNameById && id.IsNull)
                {
                    throw new Exception(ErrorStatus.KeyNotFound);
                }

                PlotStyleNameId = new PlotStyleDescriptor(id, type);
            }
        }

        /// <summary>Gets or sets the material by name: ByLayer, ByBlock, Global or one of the drawing's.</summary>
        public string Material
        {
            get => Home == null ? string.Empty : Home.MaterialName((DxfEntity)Dxf);
            set
            {
                Database drawing = Home
                    ?? HostApplicationServices.WorkingDatabase
                    ?? throw new Exception(ErrorStatus.NoDatabase);

                if (value == null)
                {
                    throw new Exception(ErrorStatus.InvalidKey);
                }

                ObjectId found = drawing.MaterialNamed(value);

                // A drawing with no dictionary of materials has every entity by layer already.
                if (found.IsNull)
                {
                    Change<DxfEntity>(e => CadEntityMaterial.Set(e, null));
                }
                else
                {
                    MaterialId = found;
                }
            }
        }

        /// <summary>Gets or sets the material by id; <see cref="ObjectId.Null"/> for an entity in no drawing.</summary>
        public ObjectId MaterialId
        {
            get => Home == null ? ObjectId.Null : Home.MaterialOf((DxfEntity)Dxf);
            set
            {
                Database drawing = Named(value);
                string handle = drawing.MaterialHandle(value);
                Change<DxfEntity>(e => CadEntityMaterial.Set(e, handle));
            }
        }

        /// <summary>Gets the name of the block the entity is in; eNullObjectId for one in none.</summary>
        public string BlockName => Home == null ? throw new Exception(ErrorStatus.NullObjectId) : Shape.BlockName;

        /// <summary>
        /// Gets the plane coordinates of the entity: for one whose normal is the Z axis, the identity.
        /// </summary>
        public virtual Matrix3d Ecs => Wrapping.From(Shape.Ecs);

        /// <summary>Gets what moves a block's entities into its place; eNotApplicable for an entity that places none.</summary>
        public virtual Matrix3d CompoundObjectTransform => throw new Exception(ErrorStatus.NotApplicable);

        /// <summary>Gets whether the entity lies in one plane.</summary>
        public virtual bool IsPlanar => Shape.IsPlanar;

        /// <summary>Gets the plane the entity lies in.</summary>
        /// <returns>The plane.</returns>
        public virtual Plane GetPlane()
        {
            GeoPlane3 plane = default;
            Refusals.Run(() => plane = Shape.GetPlane());
            return new Plane(Wrapping.From(plane.Origin), Wrapping.From(plane.Normal));
        }

        /// <summary>Gets how the entity is collided with: as a solid.</summary>
        public virtual CollisionType CollisionType => CollisionType.Solid;

        /// <summary>
        /// Gets the box the entity fills in world coordinates, its thickness not counted: a circle of radius 2 about (5, 5)
        /// is from (3, 3) to (7, 7).
        /// </summary>
        /// <exception cref="Runtime.Exception">eInvalidExtents for a ray or an xline, eNullExtents for what fills nothing.</exception>
        public virtual Extents3d GeometricExtents => Asked(OwnExtents);

        // The box a GeometryOverrule gives where one takes the entity, its base asking for the entity's own.
        private protected Extents3d Asked(Func<Extents3d> own)
        {
            if (OwnOf<Func<Extents3d>>.For(this) != null || Overruled.First<GeometryOverrule>(this) is not { } first)
            {
                return own();
            }

            Extents3d box = default;
            OwnOf<Func<Extents3d>>.With(this, own, () => box = first.GetGeomExtents(this));
            return box;
        }

        private Extents3d OwnExtents()
        {
            DxfEntity entity = Shape;

            // AutoCAD 2021 gives a line of no length the box of its one point, which the library has no shape for.
            if (entity is DxfLine line)
            {
                return Box(line.StartPoint, line.EndPoint);
            }

            // A solid whose sides cross has no shape of the library's; AutoCAD 2021 gives the box of its corners.
            if (entity is DxfSolid solid)
            {
                Extents3d corners = Box(solid.GetPointAt(0), solid.GetPointAt(1));
                corners.AddPoint(Wrapping.From(solid.GetPointAt(2)));
                corners.AddPoint(Wrapping.From(solid.GetPointAt(3)));
                return corners;
            }

            if (entity is DxfRay || entity is DxfXline)
            {
                throw new Exception(ErrorStatus.InvalidExtents);
            }

            try
            {
                GeoAabb3 box = entity.GeometricExtents;
                return Box(box.Min, box.Max);
            }
            catch (InvalidOperationException refused)
            {
                throw new Exception(ErrorStatus.NullExtents, refused.Message);
            }
        }

        private static Extents3d Box(GeoPoint3 a, GeoPoint3 b) =>
            new Extents3d(
                new Point3d(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Min(a.Z, b.Z)),
                new Point3d(Math.Max(a.X, b.X), Math.Max(a.Y, b.Y), Math.Max(a.Z, b.Z))
            );

        /// <summary>Gets <see cref="GeometricExtents"/>, or null where it has none.</summary>
        public override Extents3d? Bounds
        {
            get
            {
                try
                {
                    return GeometricExtents;
                }
                catch (Exception refused)
                    when (refused.ErrorStatus == ErrorStatus.InvalidExtents
                        || refused.ErrorStatus == ErrorStatus.NullExtents
                        || refused.ErrorStatus == ErrorStatus.InvalidInput
                    )
                {
                    return null;
                }
            }
        }

        /// <summary>
        /// Moves, turns, scales or mirrors the entity; its extended data's points move with it. A transformation that does
        /// not scale alike in all directions is refused (eCannotScaleNonUniformly), as AutoCAD 2021 refuses it for all but a
        /// point; <see cref="GetTransformedCopy"/> takes it for a line, a circle and a text.
        /// </summary>
        /// <param name="transform">The transformation.</param>
        public void TransformBy(Matrix3d transform)
        {
            if (OwnOf<Action<Matrix3d>>.For(this) == null && Overruled.First<TransformOverrule>(this) is { } first)
            {
                RequireWrite();
                OwnOf<Action<Matrix3d>>.With(this, TransformOwn, () => first.TransformBy(this, transform));
                return;
            }

            TransformOwn(transform);
        }

        internal void TransformOwn(Matrix3d transform)
        {
            if (!(Shape is DxfDBPoint) && !transform.IsUniscaledOrtho())
            {
                throw new Exception(UnevenScale);
            }

            Move(transform);
            Transformed(transform);

            // An associative array takes a scale into its distances and its objects, its INSERT left unscaled, as AutoCAD
            // 2021 keeps it.
            if (Home != null && Shape is DxfBlockReference insert && CadArrays.Holds(Home.Drawing))
            {
                Home.ArrayMoved(insert, Wrapping.To(transform));
            }
        }

        // What a transformation that scales one way more than another is refused with.
        private protected virtual ErrorStatus UnevenScale => ErrorStatus.CannotScaleNonUniformly;

        // Moves what the entity is made of; one the library has nothing to move in no drawing does it itself.
        private protected virtual void Move(Matrix3d by)
        {
            GeoTransform3 numbers = Wrapping.To(by);
            Change<DxfEntity>(e => e.TransformBy(numbers));
        }

        // A moved copy of a kind that makes its own; null for every other.
        private protected virtual Entity MovedCopy(Matrix3d by) => null;

        // What the entity breaks into.
        internal virtual IReadOnlyList<DxfEntity> Pieces() => ((DxfEntity)Dxf).Explode();

        // What a kind of entity keeps beside its data learns that it was moved.
        private protected virtual void Transformed(Matrix3d by) { }

        /// <summary>Gets a copy moved by a transformation, in no drawing.</summary>
        /// <param name="transform">The transformation.</param>
        /// <returns>The copy, of the class the transformation makes it: a circle stretched is an ellipse.</returns>
        public Entity GetTransformedCopy(Matrix3d transform) =>
            Overruled.First<TransformOverrule>(this) is { } first
                ? first.GetTransformedCopy(this, transform)
                : TransformedCopyOwn(transform);

        internal Entity TransformedCopyOwn(Matrix3d transform)
        {
            if (Shape is DxfBlockReference && !transform.IsUniscaledOrtho())
            {
                throw new Exception(ErrorStatus.CannotScaleNonUniformly);
            }

            if (MovedCopy(transform) is { } moved)
            {
                return moved;
            }

            DxfEntity copy = null;
            GeoTransform3 by = Wrapping.To(transform);
            DxfEntity from = Shape;

            // AutoCAD 2021 makes an ellipse of a circle or an arc stretched.
            if ((from is DxfCircle || from is DxfArc) && !transform.IsUniscaledOrtho())
            {
                from = AsEllipse(from);
            }

            DxfEntity source = Shape;
            Refusals.Run(() =>
            {
                copy = from.GetTransformedCopy(by);

                // AutoCAD 2021 gives the copy the extended data as it was: TransformBy alone moves its points.
                if (source.XData is { Count: > 0 } data)
                {
                    copy.XData = data;
                }
            });
            var made = (Entity)AsCopied(Detached(copy));
            (made as MPolygon)?.Moved(transform);
            return made;
        }

        // The circle or arc as an ellipse of one radius, with its look.
        private static DxfEntity AsEllipse(DxfEntity round)
        {
            var circle = round as DxfCircle;
            var arc = round as DxfArc;
            GeoVector3 normal = circle?.Normal ?? arc.Normal;
            Vector3d first = Axes(normal).X;
            var ellipse = new DxfEllipse(
                circle?.Center ?? arc.Center,
                normal,
                Wrapping.To(first * (circle?.Radius ?? arc.Radius)),
                1.0,
                arc?.StartAngle ?? 0.0,
                arc?.EndAngle ?? 2.0 * Math.PI
            );
            ellipse.SetPropertiesFrom(round);
            return ellipse;
        }

        // The entity seen along a plane's normal: a line by its ends, what lies in a plane like it by moving it there.
        private static DxfEntity Seen(DxfCurve curve, Plane plane) =>
            curve.GetProjectedCurve(
                new GeoPlane3(Wrapping.To(plane.PointOnPlane), Wrapping.To(plane.Normal)),
                Wrapping.To(plane.Normal)
            );

        private static DxfEntity Flattened(DxfEntity entity, Plane plane)
        {
            Vector3d normal = plane.Normal;

            Point3d Down(Point3d point) => point - (normal * (point - plane.PointOnPlane).DotProduct(normal));

            if (entity is DxfLine line)
            {
                Point3d start = Down(Wrapping.From(line.StartPoint));
                Point3d end = Down(Wrapping.From(line.EndPoint));
                return new DxfLine(Wrapping.To(start), Wrapping.To(end));
            }

            if (entity is DxfRay or DxfXline or DxfCurve { IsPlanar: false })
            {
                return Seen((DxfCurve)entity, plane);
            }

            if (!entity.IsPlanar || !Wrapping.From(entity.GetPlane().Normal).IsParallelTo(normal))
            {
                return entity is DxfCurve curve
                    ? Seen(curve, plane)
                    : throw new Exception(
                        ErrorStatus.NotImplementedYet,
                        "Only a curve at a slant to the plane is projected yet."
                    );
            }

            Point3d on = Wrapping.From(entity.GetPlane().Origin);
            return entity.GetTransformedCopy(Wrapping.To(Matrix3d.Displacement(Down(on) - on)));
        }

        /// <summary>
        /// Adds to a list the entities this one breaks into, in no drawing: a polyline's lines and arcs, a block reference's
        /// entities placed. This one stays as it is.
        /// </summary>
        /// <param name="entitySet">The list.</param>
        /// <exception cref="Runtime.Exception">eNotApplicable for what does not break, as a line.</exception>
        public void Explode(DBObjectCollection entitySet)
        {
            ArgumentNullException.ThrowIfNull(entitySet);

            if (
                OwnOf<Action<DBObjectCollection>>.For(this) == null
                && Overruled.First<TransformOverrule>(this) is { } first
            )
            {
                first.Explode(this, entitySet);
                return;
            }

            ExplodeOwn(entitySet);
        }

        internal void ExplodeOwn(DBObjectCollection entitySet)
        {
            // AutoCAD 2021 gives a leader's path as one polyline.
            if (Shape is DxfLeader leader && !leader.IsSplined)
            {
                ArgumentNullException.ThrowIfNull(entitySet);
                var path = new DxfPolyline();

                for (int i = 0; i < leader.NumVertices; i++)
                {
                    GeoPoint3 vertex = leader.VertexAt(i);
                    path.AddVertexAt(i, new GeoPoint2(vertex.X, vertex.Y), 0.0, 0.0, 0.0);
                }

                path.Layer = leader.Layer;
                path.Color = leader.Color;
                entitySet.Add(Detached(path));
                return;
            }

            ArgumentNullException.ThrowIfNull(entitySet);

            if (this is Region { IsNull: true })
            {
                throw new Exception(ErrorStatus.NotApplicable);
            }

            if (this is MPolygon polygon)
            {
                foreach (Polyline line in polygon.Outlines())
                {
                    entitySet.Add(line);
                }

                return;
            }

            IReadOnlyList<DxfEntity> pieces = null;
            Refusals.Run(() => pieces = Pieces());

            foreach (DxfEntity piece in pieces)
            {
                entitySet.Add(Detached(piece));
            }
        }

        /// <summary>Adds to a list the points where two entities meet.</summary>
        /// <param name="entityPointer">The other entity.</param>
        /// <param name="intersectType">Which of the two is extended.</param>
        /// <param name="points">Where the points are added.</param>
        /// <param name="thisGraphicSystemMarker">Ignored: the whole entity is met.</param>
        /// <param name="otherGraphicSystemMarker">Ignored: the whole entity is met.</param>
        public void IntersectWith(
            Entity entityPointer,
            Intersect intersectType,
            Point3dCollection points,
            IntPtr thisGraphicSystemMarker,
            IntPtr otherGraphicSystemMarker
        )
        {
            if (Overruled.First<GeometryOverrule>(this) is { } first)
            {
                first.IntersectWith(
                    this,
                    entityPointer,
                    intersectType,
                    points,
                    thisGraphicSystemMarker,
                    otherGraphicSystemMarker
                );
                return;
            }

            MeetOwn(entityPointer, intersectType, null, points);
        }

        /// <summary>Adds to a list the points where two entities appear to meet, seen along a plane's normal.</summary>
        /// <param name="entityPointer">The other entity.</param>
        /// <param name="intersectType">Which of the two is extended.</param>
        /// <param name="projectionPlane">The plane both are projected on.</param>
        /// <param name="points">Where the points are added, on the plane.</param>
        /// <param name="thisGraphicSystemMarker">Ignored: the whole entity is met.</param>
        /// <param name="otherGraphicSystemMarker">Ignored: the whole entity is met.</param>
        public void IntersectWith(
            Entity entityPointer,
            Intersect intersectType,
            Plane projectionPlane,
            Point3dCollection points,
            IntPtr thisGraphicSystemMarker,
            IntPtr otherGraphicSystemMarker
        )
        {
            ArgumentNullException.ThrowIfNull(projectionPlane);

            if (Overruled.First<GeometryOverrule>(this) is { } first)
            {
                first.IntersectWith(
                    this,
                    entityPointer,
                    intersectType,
                    projectionPlane,
                    points,
                    thisGraphicSystemMarker,
                    otherGraphicSystemMarker
                );
                return;
            }

            MeetOwn(entityPointer, intersectType, projectionPlane, points);
        }

        /// <summary>As the overload with <see cref="IntPtr"/> markers, which AutoCAD marks obsolete.</summary>
        /// <param name="entityPointer">The other entity.</param>
        /// <param name="intersectType">Which of the two is extended.</param>
        /// <param name="points">Where the points are added.</param>
        /// <param name="thisGraphicSystemMarker">Ignored.</param>
        /// <param name="otherGraphicSystemMarker">Ignored.</param>
        [Obsolete("Use the overload that takes IntPtr markers.")]
        public void IntersectWith(
            Entity entityPointer,
            Intersect intersectType,
            Point3dCollection points,
            long thisGraphicSystemMarker,
            long otherGraphicSystemMarker
        ) => Meet(entityPointer, intersectType, null, points, false);

        /// <summary>As the overload with <see cref="IntPtr"/> markers, which AutoCAD marks obsolete.</summary>
        /// <param name="entityPointer">The other entity.</param>
        /// <param name="intersectType">Which of the two is extended.</param>
        /// <param name="projectionPlane">The plane both are projected on.</param>
        /// <param name="points">Where the points are added.</param>
        /// <param name="thisGraphicSystemMarker">Ignored.</param>
        /// <param name="otherGraphicSystemMarker">Ignored.</param>
        [Obsolete("Use the overload that takes IntPtr markers.")]
        public void IntersectWith(
            Entity entityPointer,
            Intersect intersectType,
            Plane projectionPlane,
            Point3dCollection points,
            long thisGraphicSystemMarker,
            long otherGraphicSystemMarker
        ) => Meet(entityPointer, intersectType, projectionPlane ?? throw new NullReferenceException(), points, false);

        /// <summary>Adds to a list the points where two entities meet, none where their boxes are apart.</summary>
        /// <param name="entityPointer">The other entity.</param>
        /// <param name="intersectType">Which of the two is extended.</param>
        /// <param name="points">Where the points are added.</param>
        /// <param name="thisGraphicSystemMarker">Ignored.</param>
        /// <param name="otherGraphicSystemMarker">Ignored.</param>
        public void BoundingBoxIntersectWith(
            Entity entityPointer,
            Intersect intersectType,
            Point3dCollection points,
            IntPtr thisGraphicSystemMarker,
            IntPtr otherGraphicSystemMarker
        ) => Meet(entityPointer, intersectType, null, points, true);

        /// <summary>As <see cref="BoundingBoxIntersectWith(Entity, Intersect, Point3dCollection, IntPtr, IntPtr)"/>, seen along a plane's normal.</summary>
        /// <param name="entityPointer">The other entity.</param>
        /// <param name="intersectType">Which of the two is extended.</param>
        /// <param name="projectionPlane">The plane.</param>
        /// <param name="points">Where the points are added.</param>
        /// <param name="thisGraphicSystemMarker">Ignored.</param>
        /// <param name="otherGraphicSystemMarker">Ignored.</param>
        public void BoundingBoxIntersectWith(
            Entity entityPointer,
            Intersect intersectType,
            Plane projectionPlane,
            Point3dCollection points,
            IntPtr thisGraphicSystemMarker,
            IntPtr otherGraphicSystemMarker
        ) => Meet(entityPointer, intersectType, projectionPlane ?? throw new NullReferenceException(), points, true);

        /// <summary>As the overload with <see cref="IntPtr"/> markers, which AutoCAD marks obsolete.</summary>
        /// <param name="entityPointer">The other entity.</param>
        /// <param name="intersectType">Which of the two is extended.</param>
        /// <param name="points">Where the points are added.</param>
        /// <param name="thisGraphicSystemMarker">Ignored.</param>
        /// <param name="otherGraphicSystemMarker">Ignored.</param>
        [Obsolete("Use the overload that takes IntPtr markers.")]
        public void BoundingBoxIntersectWith(
            Entity entityPointer,
            Intersect intersectType,
            Point3dCollection points,
            long thisGraphicSystemMarker,
            long otherGraphicSystemMarker
        ) => Meet(entityPointer, intersectType, null, points, true);

        /// <summary>As the overload with <see cref="IntPtr"/> markers, which AutoCAD marks obsolete.</summary>
        /// <param name="entityPointer">The other entity.</param>
        /// <param name="intersectType">Which of the two is extended.</param>
        /// <param name="projectionPlane">The plane.</param>
        /// <param name="points">Where the points are added.</param>
        /// <param name="thisGraphicSystemMarker">Ignored.</param>
        /// <param name="otherGraphicSystemMarker">Ignored.</param>
        [Obsolete("Use the overload that takes IntPtr markers.")]
        public void BoundingBoxIntersectWith(
            Entity entityPointer,
            Intersect intersectType,
            Plane projectionPlane,
            Point3dCollection points,
            long thisGraphicSystemMarker,
            long otherGraphicSystemMarker
        ) => Meet(entityPointer, intersectType, projectionPlane ?? throw new NullReferenceException(), points, true);

        internal void MeetOwn(Entity other, Intersect how, Plane plane, Point3dCollection points) =>
            Meet(other, how, plane, points, false);

        private void Meet(Entity other, Intersect how, Plane plane, Point3dCollection points, bool boxes)
        {
            ArgumentNullException.ThrowIfNull(other);
            ArgumentNullException.ThrowIfNull(points);
            DxfEntity mine = Shape;
            DxfEntity theirs = other.Shape;
            var found = new List<GeoPoint3>();
            // A multiline is met where the lines and arcs it is drawn as are.
            if (this is Mline || other is Mline)
            {
                MeetPieces(
                    this is Mline ? Pieces() : new[] { mine },
                    other is Mline ? other.Pieces() : new[] { theirs }
                );
                return;
            }

            void MeetPieces(IReadOnlyList<DxfEntity> ofThis, IReadOnlyList<DxfEntity> ofOther)
            {
                foreach (DxfEntity first in ofThis)
                {
                    foreach (DxfEntity second in ofOther)
                    {
                        Refusals.Run(() =>
                        {
                            DxfEntity a = plane == null ? first : Flattened(first, plane);
                            DxfEntity b = plane == null ? second : Flattened(second, plane);

                            foreach (
                                GeoPoint3 point in boxes
                                    ? a.BoundingBoxIntersectWith(b, (DxfIntersect)how)
                                    : a.IntersectWith(b, (DxfIntersect)how)
                            )
                            {
                                points.Add(Wrapping.From(point));
                            }
                        });
                    }
                }
            }

            Refusals.Run(() =>
            {
                DxfEntity first = mine;
                DxfEntity second = theirs;

                if (plane != null)
                {
                    first = Flattened(mine, plane);
                    second = Flattened(theirs, plane);
                }

                IReadOnlyList<GeoPoint3> met =
                    boxes ? first.BoundingBoxIntersectWith(second, (DxfIntersect)how)
                    // A dimension is met where the lines and arcs of its picture are.
                    : first is DxfDimension dimension
                        ? dimension
                            .Explode()
                            .OfType<DxfCurve>()
                            .SelectMany(piece => piece.IntersectWith(second, (DxfIntersect)how))
                            .ToList()
                    : first.IntersectWith(second, (DxfIntersect)how);

                // AutoCAD 2021 gives the points on this entity, not on the plane it is seen along.
                foreach (GeoPoint3 point in InOrder(first, second, met, how))
                {
                    found.Add(plane == null ? point : OnSelf(mine, point, Wrapping.To(plane.Normal)));
                }
            });

            foreach (GeoPoint3 point in found)
            {
                points.Add(Wrapping.From(point));
            }
        }

        private static GeoPoint3 OnSelf(DxfEntity entity, GeoPoint3 point, GeoVector3 along)
        {
            var sight = new DxfLine(point, point + along);
            IReadOnlyList<GeoPoint3> on = entity.IntersectWith(sight, DxfIntersect.ExtendArgument);
            return on.Count > 0 ? on[0] : point;
        }

        /// <summary>Joins another curve into this one, by the rules of JOIN.</summary>
        /// <param name="secondaryEntity">The curve, which stays for the tool to erase.</param>
        /// <exception cref="Runtime.Exception">eNotApplicable where the two are not joined.</exception>
        public void JoinEntity(Entity secondaryEntity)
        {
            // A null is AutoCAD 2021's NullReferenceException for what joins, and eNotApplicable for what does not.
            if (secondaryEntity == null)
            {
                throw Shape is DxfLine or DxfArc or DxfEllipse or DxfPolyline or DxfSpline
                    ? new NullReferenceException()
                    : new Exception(ErrorStatus.NotApplicable);
            }

            DxfEntity other = secondaryEntity.Shape;
            Change<DxfEntity>(e =>
            {
                try
                {
                    e.JoinEntity(other);
                }
                catch (System.Exception refused) when (refused is ArgumentException or InvalidOperationException)
                {
                    throw new Exception(NotJoined(e, new[] { other }), refused.Message);
                }
            });
        }

        /// <summary>Joins other curves into this one, those that do not join left out.</summary>
        /// <param name="otherEntities">The curves.</param>
        /// <returns>Which of them were joined, by place.</returns>
        public IntegerCollection JoinEntities(Entity[] otherEntities)
        {
            ArgumentNullException.ThrowIfNull(otherEntities);
            var others = new List<DxfEntity>();

            foreach (Entity other in otherEntities)
            {
                others.Add((other ?? throw new NullReferenceException()).Shape);
            }

            var joined = new IntegerCollection();
            Change<DxfEntity>(e =>
            {
                try
                {
                    foreach (int index in e.JoinEntities(others))
                    {
                        joined.Add(index);
                    }
                }
                catch (System.Exception refused) when (refused is ArgumentException or InvalidOperationException)
                {
                    throw new Exception(NotJoined(e, others), refused.Message);
                }

                // AutoCAD 2021 answers no join at all with a refusal, not with an empty list.
                if (joined.Count == 0)
                {
                    throw new Exception(NotJoined(e, others));
                }
            });
            return joined;
        }

        // What AutoCAD 2021 says of a join that joins nothing, measured for every pair of its curves: eInvalidInput for an
        // arc and an ellipse, and for a line given anything but lines; eNotApplicable for the others.
        private static ErrorStatus NotJoined(DxfEntity primary, IReadOnlyList<DxfEntity> others) =>
            primary is DxfArc or DxfEllipse || (primary is DxfLine && others.Any(other => other is not DxfLine))
                ? ErrorStatus.InvalidInput
                : ErrorStatus.NotApplicable;

        /// <summary>Gets the hyperlinks of the entity.</summary>
        public HyperLinkCollection Hyperlinks => new HyperLinkCollection(this);

        internal DxfHyperLinkCollection Links => Shape.Hyperlinks;

        internal void ChangeLinks(Action<DxfHyperLinkCollection> write) => Change<DxfEntity>(e => write(e.Hyperlinks));

        /// <summary>Gives the entity the layer, colour, linetype and the other current properties of its drawing, or of the one in hand.</summary>
        public void SetDatabaseDefaults() =>
            SetDatabaseDefaults(
                Home ?? HostApplicationServices.WorkingDatabase ?? throw new Exception(ErrorStatus.NoDatabase)
            );

        /// <summary>Gives the entity the layer, colour, linetype and the other current properties of a drawing.</summary>
        /// <param name="sourceDatabase">The drawing.</param>
        public void SetDatabaseDefaults(Database sourceDatabase)
        {
            ArgumentNullException.ThrowIfNull(sourceDatabase);
            DxfDatabase drawing = sourceDatabase.Drawing;
            Change<DxfEntity>(e => e.SetDatabaseDefaults(drawing));
            Set |= Given.Layer | Given.Color | Given.Linetype | Given.LinetypeScale | Given.LineWeight;
            TakeCurrentWords(drawing);
        }

        /// <summary>Gives the entity the layer, colour, linetype, lineweight, scale and the like of another.</summary>
        /// <param name="entityPointer">The other entity.</param>
        public void SetPropertiesFrom(Entity entityPointer)
        {
            ArgumentNullException.ThrowIfNull(entityPointer);
            DxfEntity source = entityPointer.Shape;
            Change<DxfEntity>(e => e.SetPropertiesFrom(source));
            Set |= Given.Layer | Given.Color | Given.Linetype | Given.LinetypeScale | Given.LineWeight;
        }

        /// <summary>Puts the entity on a layer.</summary>
        /// <param name="newValue">The layer.</param>
        /// <param name="allowHidden">Ignored: every layer is taken.</param>
        public virtual void SetLayerId(ObjectId newValue, bool allowHidden) => LayerId = newValue;

        /// <summary>Has the entity, open for write, drawn anew when its transaction ends.</summary>
        /// <param name="setModified">Whether it counts as changed.</param>
        public void RecordGraphicsModified(bool setModified)
        {
            if (setModified)
            {
                Change<DxfEntity>(e => { });
            }
        }
    }
}
