using System;
using OpenCAD2D.Geometry;
using OpenCAD2D.GraphicsInterface;
using OpenCAD2D.Hosting;
using OpenCAD2D.Runtime;

namespace OpenCAD2D.DatabaseServices
{
    // What AutoCAD 2021 does was measured in accoreconsole: what its commands ask of an overrule, and what becomes of an
    // object whose overrule throws or calls no base.

    /// <summary>
    /// What happens to objects as they are opened, erased and copied, as AutoCAD's <c>ObjectOverrule</c>. A throw refuses:
    /// ERASE leaves an object whose <see cref="Erase"/> threw, COPY makes no copy of one whose <see cref="DeepClone"/>
    /// threw, and a command leaves alone one whose <see cref="Open"/> threw.
    /// </summary>
    public abstract class ObjectOverrule : Overrule
    {
        /// <summary>Makes an overrule, which does nothing until it is added.</summary>
        protected ObjectOverrule() { }

        /// <summary>Told as an object is opened: by a tool, and for write by a command of the app before it changes it.</summary>
        /// <param name="dbObject">The object.</param>
        /// <param name="mode">What it is opened for.</param>
        public virtual void Open(DBObject dbObject, OpenMode mode) =>
            Overruled.Next(this, dbObject)?.Open(dbObject, mode);

        /// <summary>Told as an object opened before is closed.</summary>
        /// <param name="dbObject">The object.</param>
        public virtual void Close(DBObject dbObject) => Overruled.Next(this, dbObject)?.Close(dbObject);

        /// <summary>Told where what was done to an open object is taken back, before it is closed.</summary>
        /// <param name="dbObject">The object.</param>
        public virtual void Cancel(DBObject dbObject) => Overruled.Next(this, dbObject)?.Cancel(dbObject);

        /// <summary>
        /// Told as an object is erased or brought back (OOPS). As in AutoCAD 2021 the object is erased though the base is
        /// not called; only a throw keeps it.
        /// </summary>
        /// <param name="dbObject">The object.</param>
        /// <param name="erasing">True where it is erased.</param>
        public virtual void Erase(DBObject dbObject, bool erasing) =>
            Overruled.Next(this, dbObject)?.Erase(dbObject, erasing);

        /// <summary>Copies an object into its owner (COPY, MIRROR, a clone of a tool's): nothing is copied where the base is not called.</summary>
        /// <param name="dbObject">The object.</param>
        /// <param name="ownerObject">The block the copy goes into.</param>
        /// <param name="idMap">The ids copied, each with its copy's.</param>
        /// <param name="isPrimary">True for an object asked for itself, not one brought by another.</param>
        /// <returns>The copy; null where none was made.</returns>
        public virtual DBObject DeepClone(DBObject dbObject, DBObject ownerObject, IdMapping idMap, bool isPrimary)
        {
            if (Overruled.Next(this, dbObject) is { } next)
            {
                return next.DeepClone(dbObject, ownerObject, idMap, isPrimary);
            }

            return OwnOf<Func<DBObject>>.For(dbObject)?.Invoke();
        }

        /// <summary>Copies an object into another drawing (WBLOCK): the object is left out where the base is not called.</summary>
        /// <param name="dbObject">The object.</param>
        /// <param name="ownerObject">What the copy goes into.</param>
        /// <param name="idMap">The ids copied.</param>
        /// <param name="isPrimary">True for an object asked for itself.</param>
        /// <returns>The copy; null where none was made. WBLOCK writes its own copy of the object, not this one.</returns>
        public virtual DBObject WblockClone(DBObject dbObject, RXObject ownerObject, IdMapping idMap, bool isPrimary)
        {
            if (Overruled.Next(this, dbObject) is { } next)
            {
                return next.WblockClone(dbObject, ownerObject, idMap, isPrimary);
            }

            return OwnOf<Func<DBObject>>.For(dbObject)?.Invoke();
        }

        /// <inheritdoc/>
        public sealed override void SetCustomFilter() => FilterByCustom();

        /// <inheritdoc/>
        public sealed override void SetExtensionDictionaryEntryFilter(string entryName) => FilterByEntry(entryName);

        /// <inheritdoc/>
        public sealed override void SetIdFilter(ObjectId[] ids) => FilterByIds(ids);

        /// <inheritdoc/>
        public sealed override void SetNoFilter() => FilterByNone();

        /// <inheritdoc/>
        public sealed override void SetXDataFilter(string registeredApplicationName) =>
            FilterByXData(registeredApplicationName);
    }

    /// <summary>
    /// How an entity is moved, copied and broken up, as AutoCAD's <c>TransformOverrule</c>. MOVE, ROTATE, SCALE and MIRROR
    /// ask <see cref="TransformBy"/> (of the copy, where they copy), EXPLODE asks <see cref="Explode"/>; a throw leaves the
    /// entity as it is, and so does a <see cref="TransformBy"/> that does not call the base. STRETCH asks none of these.
    /// </summary>
    public abstract class TransformOverrule : Overrule
    {
        /// <summary>Makes an overrule, which does nothing until it is added.</summary>
        protected TransformOverrule() { }

        /// <summary>Moves, turns, scales or mirrors an entity.</summary>
        /// <param name="entity">The entity, open for write.</param>
        /// <param name="transform">The transformation.</param>
        public virtual void TransformBy(Entity entity, Matrix3d transform)
        {
            if (Overruled.Next(this, entity) is { } next)
            {
                next.TransformBy(entity, transform);
            }
            else if (OwnOf<Action<Matrix3d>>.For(entity) is { } own)
            {
                own(transform);
            }
            else
            {
                ArgumentNullException.ThrowIfNull(entity);
                entity.TransformOwn(transform);
            }
        }

        /// <summary>Gives a copy of an entity moved by a transformation, in no drawing.</summary>
        /// <param name="entity">The entity.</param>
        /// <param name="transform">The transformation.</param>
        /// <returns>The copy.</returns>
        public virtual Entity GetTransformedCopy(Entity entity, Matrix3d transform)
        {
            if (Overruled.Next(this, entity) is { } next)
            {
                return next.GetTransformedCopy(entity, transform);
            }

            ArgumentNullException.ThrowIfNull(entity);
            return entity.TransformedCopyOwn(transform);
        }

        /// <summary>Adds to a list what an entity breaks into; a command erases the entity and adds these in its place.</summary>
        /// <param name="entity">The entity.</param>
        /// <param name="entitySet">The list.</param>
        /// <exception cref="Runtime.Exception">eNotApplicable from the base for what does not break, as a line.</exception>
        public virtual void Explode(Entity entity, DBObjectCollection entitySet)
        {
            if (Overruled.Next(this, entity) is { } next)
            {
                next.Explode(entity, entitySet);
            }
            else if (OwnOf<Action<DBObjectCollection>>.For(entity) is { } own)
            {
                own(entitySet);
            }
            else
            {
                ArgumentNullException.ThrowIfNull(entity);
                entity.ExplodeOwn(entitySet);
            }
        }

        /// <summary>
        /// Gets whether a drag of an entity moves a copy of it, true from the base. OpenCAD2D always drags a copy, so this is
        /// asked only where a tool calls <see cref="Entity.CloneMeForDragging"/>.
        /// </summary>
        /// <param name="entity">The entity.</param>
        /// <returns>True.</returns>
        public virtual bool CloneMeForDragging(Entity entity) =>
            Overruled.Next(this, entity)?.CloneMeForDragging(entity) ?? true;

        /// <summary>
        /// Gets whether an entity is hidden while it is dragged, true from the base. Asked of a tool that calls it through the
        /// chain only, as AutoCAD 2021's console asks it of none.
        /// </summary>
        /// <param name="entity">The entity.</param>
        /// <returns>True.</returns>
        public virtual bool HideMeForDragging(Entity entity) =>
            Overruled.Next(this, entity)?.HideMeForDragging(entity) ?? true;

        /// <inheritdoc/>
        public sealed override void SetCustomFilter() => FilterByCustom();

        /// <inheritdoc/>
        public sealed override void SetExtensionDictionaryEntryFilter(string entryName) => FilterByEntry(entryName);

        /// <inheritdoc/>
        public sealed override void SetIdFilter(ObjectId[] ids) => FilterByIds(ids);

        /// <inheritdoc/>
        public sealed override void SetNoFilter() => FilterByNone();

        /// <inheritdoc/>
        public sealed override void SetXDataFilter(string registeredApplicationName) =>
            FilterByXData(registeredApplicationName);
    }

    /// <summary>
    /// The box and the meeting points of an entity, as AutoCAD's <c>GeometryOverrule</c>: asked by
    /// <see cref="Entity.GeometricExtents"/> and <see cref="Entity.IntersectWith(Entity, Intersect, Point3dCollection, IntPtr, IntPtr)"/>.
    /// As in AutoCAD 2021, ZOOM Extents, a window selection, TRIM and the INT snap ask neither: they use what is drawn.
    /// </summary>
    public abstract class GeometryOverrule : Overrule
    {
        /// <summary>Makes an overrule, which does nothing until it is added.</summary>
        protected GeometryOverrule() { }

        /// <summary>Gets the box of an entity in world coordinates.</summary>
        /// <param name="entity">The entity.</param>
        /// <returns>The box; the base gives the entity's own.</returns>
        public virtual Extents3d GetGeomExtents(Entity entity)
        {
            if (Overruled.Next(this, entity) is { } next)
            {
                return next.GetGeomExtents(entity);
            }

            ArgumentNullException.ThrowIfNull(entity);
            return OwnOf<Func<Extents3d>>.For(entity) is { } own ? own() : entity.GeometricExtents;
        }

        /// <summary>Adds to a list the points where an entity meets another.</summary>
        /// <param name="entity">The entity.</param>
        /// <param name="ent">The other.</param>
        /// <param name="intType">Which of the two is extended.</param>
        /// <param name="points">Where the points are added.</param>
        /// <param name="thisGsMarker">The part of the entity, 0 for all.</param>
        /// <param name="otherGsMarker">The part of the other, 0 for all.</param>
        public virtual void IntersectWith(
            Entity entity,
            Entity ent,
            Intersect intType,
            Point3dCollection points,
            IntPtr thisGsMarker,
            IntPtr otherGsMarker
        )
        {
            if (Overruled.Next(this, entity) is { } next)
            {
                next.IntersectWith(entity, ent, intType, points, thisGsMarker, otherGsMarker);
            }
            else
            {
                ArgumentNullException.ThrowIfNull(entity);
                entity.MeetOwn(ent, intType, null, points);
            }
        }

        /// <summary>Adds to a list the points where an entity appears to meet another, seen along a plane's normal.</summary>
        /// <param name="entity">The entity.</param>
        /// <param name="ent">The other.</param>
        /// <param name="intType">Which of the two is extended.</param>
        /// <param name="projPlane">The plane.</param>
        /// <param name="points">Where the points are added.</param>
        /// <param name="thisGsMarker">The part of the entity, 0 for all.</param>
        /// <param name="otherGsMarker">The part of the other, 0 for all.</param>
        public virtual void IntersectWith(
            Entity entity,
            Entity ent,
            Intersect intType,
            Plane projPlane,
            Point3dCollection points,
            IntPtr thisGsMarker,
            IntPtr otherGsMarker
        )
        {
            if (Overruled.Next(this, entity) is { } next)
            {
                next.IntersectWith(entity, ent, intType, projPlane, points, thisGsMarker, otherGsMarker);
            }
            else
            {
                ArgumentNullException.ThrowIfNull(entity);
                entity.MeetOwn(ent, intType, projPlane, points);
            }
        }

        /// <inheritdoc/>
        public sealed override void SetCustomFilter() => FilterByCustom();

        /// <inheritdoc/>
        public sealed override void SetExtensionDictionaryEntryFilter(string entryName) => FilterByEntry(entryName);

        /// <inheritdoc/>
        public sealed override void SetIdFilter(ObjectId[] ids) => FilterByIds(ids);

        /// <inheritdoc/>
        public sealed override void SetNoFilter() => FilterByNone();

        /// <inheritdoc/>
        public sealed override void SetXDataFilter(string registeredApplicationName) =>
            FilterByXData(registeredApplicationName);
    }

    /// <summary>
    /// What LIST and DBLIST write of an entity, as AutoCAD's <c>PropertiesOverrule</c>: the base writes the command's own
    /// lines, so words written before or after it stand before or after them, and without it only the tool's words stand.
    /// </summary>
    public abstract class PropertiesOverrule : Overrule
    {
        /// <summary>Makes an overrule, which does nothing until it is added.</summary>
        protected PropertiesOverrule() { }

        /// <summary>Lists an entity; a throw stops the command's listing of it.</summary>
        /// <param name="entity">The entity.</param>
        public virtual void List(Entity entity)
        {
            if (Overruled.Next(this, entity) is { } next)
            {
                next.List(entity);
            }
            else
            {
                ArgumentNullException.ThrowIfNull(entity);
                OwnOf<Action>.For(entity)?.Invoke();
            }
        }

        /// <inheritdoc/>
        public sealed override void SetCustomFilter() => FilterByCustom();

        /// <inheritdoc/>
        public sealed override void SetExtensionDictionaryEntryFilter(string entryName) => FilterByEntry(entryName);

        /// <inheritdoc/>
        public sealed override void SetIdFilter(ObjectId[] ids) => FilterByIds(ids);

        /// <inheritdoc/>
        public sealed override void SetNoFilter() => FilterByNone();

        /// <inheritdoc/>
        public sealed override void SetXDataFilter(string registeredApplicationName) =>
            FilterByXData(registeredApplicationName);
    }

    /// <summary>
    /// The points object snaps find on an entity, as AutoCAD's <c>OsnapOverrule</c>: asked for each snap in force of an
    /// entity under the aperture, and the point nearest the cursor of all given is taken, however far. Without the base
    /// only the tool's points are found; a throw leaves nothing to snap to.
    /// </summary>
    public abstract class OsnapOverrule : Overrule
    {
        /// <summary>Makes an overrule, which does nothing until it is added.</summary>
        protected OsnapOverrule() { }

        /// <summary>Adds to a list the points of one snap of an entity. The base adds the entity's own.</summary>
        /// <param name="entity">The entity.</param>
        /// <param name="snapMode">The snap.</param>
        /// <param name="gsSelectionMark">0: the whole entity.</param>
        /// <param name="pickPoint">Where the cursor is.</param>
        /// <param name="lastPoint">The point drawn from, the origin where there is none.</param>
        /// <param name="viewTransform">The view; the identity.</param>
        /// <param name="snapPoints">Where the points are added.</param>
        /// <param name="geometryIds">Left empty.</param>
        public virtual void GetObjectSnapPoints(
            Entity entity,
            ObjectSnapModes snapMode,
            IntPtr gsSelectionMark,
            Point3d pickPoint,
            Point3d lastPoint,
            Matrix3d viewTransform,
            Point3dCollection snapPoints,
            IntegerCollection geometryIds
        )
        {
            if (Overruled.Next(this, entity) is { } next)
            {
                next.GetObjectSnapPoints(
                    entity,
                    snapMode,
                    gsSelectionMark,
                    pickPoint,
                    lastPoint,
                    viewTransform,
                    snapPoints,
                    geometryIds
                );
            }
            else
            {
                ArgumentNullException.ThrowIfNull(entity);
                OwnOf<Action<Point3dCollection>>.For(entity)?.Invoke(snapPoints);
            }
        }

        /// <summary>
        /// Adds to a list the points of one snap of an entity placed by a block's insertion. This is the one asked, and its
        /// base asks the other, as in AutoCAD 2021.
        /// </summary>
        /// <param name="entity">The entity.</param>
        /// <param name="snapMode">The snap.</param>
        /// <param name="gsSelectionMark">0: the whole entity.</param>
        /// <param name="pickPoint">Where the cursor is.</param>
        /// <param name="lastPoint">The point drawn from.</param>
        /// <param name="viewTransform">The view.</param>
        /// <param name="snapPoints">Where the points are added.</param>
        /// <param name="geometryIds">Left empty.</param>
        /// <param name="insertionMat">The insertion; the identity for an entity of the space.</param>
        public virtual void GetObjectSnapPoints(
            Entity entity,
            ObjectSnapModes snapMode,
            IntPtr gsSelectionMark,
            Point3d pickPoint,
            Point3d lastPoint,
            Matrix3d viewTransform,
            Point3dCollection snapPoints,
            IntegerCollection geometryIds,
            Matrix3d insertionMat
        ) =>
            GetObjectSnapPoints(
                entity,
                snapMode,
                gsSelectionMark,
                pickPoint,
                lastPoint,
                viewTransform,
                snapPoints,
                geometryIds
            );

        /// <summary>
        /// Gets whether the entities inside a block reference are snapped to; where false only the reference's insertion
        /// point is.
        /// </summary>
        /// <param name="entity">The block reference.</param>
        /// <returns>True from the base.</returns>
        public virtual bool IsContentSnappable(Entity entity) =>
            Overruled.Next(this, entity)?.IsContentSnappable(entity) ?? true;

        /// <inheritdoc/>
        public sealed override void SetCustomFilter() => FilterByCustom();

        /// <inheritdoc/>
        public sealed override void SetExtensionDictionaryEntryFilter(string entryName) => FilterByEntry(entryName);

        /// <inheritdoc/>
        public sealed override void SetIdFilter(ObjectId[] ids) => FilterByIds(ids);

        /// <inheritdoc/>
        public sealed override void SetNoFilter() => FilterByNone();

        /// <inheritdoc/>
        public sealed override void SetXDataFilter(string registeredApplicationName) =>
            FilterByXData(registeredApplicationName);
    }

    /// <summary>
    /// The grips of an entity and what dragging them does, as AutoCAD's <c>GripOverrule</c>. A tool overrides one pair:
    /// the points and indices, or the <see cref="GripData"/>. The <see cref="GripData"/> one is asked first, and the points
    /// where it gives none. STRETCH asks <see cref="GetStretchPoints"/> and <see cref="MoveStretchPointsAt"/>.
    /// </summary>
    public abstract class GripOverrule : Overrule
    {
        /// <summary>Makes an overrule, which does nothing until it is added.</summary>
        protected GripOverrule() { }

        /// <summary>Adds to a list the grip points of an entity. The base adds the entity's own.</summary>
        /// <param name="entity">The entity.</param>
        /// <param name="gripPoints">Where the points are added.</param>
        /// <param name="snapModes">Left empty.</param>
        /// <param name="geometryIds">Left empty.</param>
        public virtual void GetGripPoints(
            Entity entity,
            Point3dCollection gripPoints,
            IntegerCollection snapModes,
            IntegerCollection geometryIds
        )
        {
            if (Overruled.Next(this, entity) is { } next)
            {
                next.GetGripPoints(entity, gripPoints, snapModes, geometryIds);
            }
            else
            {
                ArgumentNullException.ThrowIfNull(entity);
                entity.GripPointsOwn(gripPoints);
            }
        }

        /// <summary>
        /// Adds to a list the grips of an entity as <see cref="GripData"/>. The base adds none: an entity has no grip of this
        /// kind of its own, and where none is added the points of the other method are the grips.
        /// </summary>
        /// <param name="entity">The entity.</param>
        /// <param name="grips">Where the grips are added.</param>
        /// <param name="curViewUnitSize">The drawing units of one pixel; 0 where no view is known.</param>
        /// <param name="gripSize">GRIPSIZE, in pixels.</param>
        /// <param name="curViewDir">The way the view looks: down the Z axis.</param>
        /// <param name="bitFlags">Which grips are asked for.</param>
        public virtual void GetGripPoints(
            Entity entity,
            GripDataCollection grips,
            double curViewUnitSize,
            int gripSize,
            Vector3d curViewDir,
            GetGripPointsFlags bitFlags
        ) =>
            Overruled.Next(this, entity)?.GetGripPoints(entity, grips, curViewUnitSize, gripSize, curViewDir, bitFlags);

        /// <summary>Adds to a list the points STRETCH moves. The base adds the entity's own.</summary>
        /// <param name="entity">The entity.</param>
        /// <param name="stretchPoints">Where the points are added.</param>
        public virtual void GetStretchPoints(Entity entity, Point3dCollection stretchPoints)
        {
            if (Overruled.Next(this, entity) is { } next)
            {
                next.GetStretchPoints(entity, stretchPoints);
            }
            else
            {
                ArgumentNullException.ThrowIfNull(entity);

                if (OwnOf<Action<Point3dCollection>>.For(entity) is { } own)
                {
                    own(stretchPoints);
                }
                else
                {
                    entity.StretchPointsOwn(stretchPoints);
                }
            }
        }

        /// <summary>Moves grips named by their places in the list of points.</summary>
        /// <param name="entity">The entity, open for write.</param>
        /// <param name="indices">The places.</param>
        /// <param name="offset">How far.</param>
        public virtual void MoveGripPointsAt(Entity entity, IntegerCollection indices, Vector3d offset)
        {
            if (Overruled.Next(this, entity) is { } next)
            {
                next.MoveGripPointsAt(entity, indices, offset);
            }
            else
            {
                ArgumentNullException.ThrowIfNull(entity);
                entity.MoveGripsOwn(indices, offset);
            }
        }

        /// <summary>Moves grips of <see cref="GripData"/>. The base moves nothing, the entity having none of its own.</summary>
        /// <param name="entity">The entity, open for write.</param>
        /// <param name="grips">The hot grips, the very objects the tool gave.</param>
        /// <param name="offset">How far.</param>
        /// <param name="bitFlags">How the point was found.</param>
        public virtual void MoveGripPointsAt(
            Entity entity,
            GripDataCollection grips,
            Vector3d offset,
            MoveGripPointsFlags bitFlags
        ) => Overruled.Next(this, entity)?.MoveGripPointsAt(entity, grips, offset, bitFlags);

        /// <summary>Moves points named by their places in the list of stretch points. The base moves the entity's own.</summary>
        /// <param name="entity">The entity, open for write.</param>
        /// <param name="indices">The places.</param>
        /// <param name="offset">How far.</param>
        public virtual void MoveStretchPointsAt(Entity entity, IntegerCollection indices, Vector3d offset)
        {
            if (Overruled.Next(this, entity) is { } next)
            {
                next.MoveStretchPointsAt(entity, indices, offset);
            }
            else
            {
                ArgumentNullException.ThrowIfNull(entity);

                if (OwnOf<Action<IntegerCollection, Vector3d>>.For(entity) is { } own)
                {
                    own(indices, offset);
                }
                else
                {
                    entity.MoveStretchOwn(indices, offset);
                }
            }
        }

        /// <summary>Told <see cref="GripStatus.GripsDone"/> after a drag of the entity's grips.</summary>
        /// <param name="entity">The entity.</param>
        /// <param name="status">What happened.</param>
        public virtual void OnGripStatusChanged(Entity entity, GripStatus status) =>
            Overruled.Next(this, entity)?.OnGripStatusChanged(entity, status);

        /// <inheritdoc/>
        public sealed override void SetCustomFilter() => FilterByCustom();

        /// <inheritdoc/>
        public sealed override void SetExtensionDictionaryEntryFilter(string entryName) => FilterByEntry(entryName);

        /// <inheritdoc/>
        public sealed override void SetIdFilter(ObjectId[] ids) => FilterByIds(ids);

        /// <inheritdoc/>
        public sealed override void SetNoFilter() => FilterByNone();

        /// <inheritdoc/>
        public sealed override void SetXDataFilter(string registeredApplicationName) =>
            FilterByXData(registeredApplicationName);
    }

    /// <summary>
    /// What <see cref="Entity.Highlight()"/> and <see cref="Entity.Unhighlight()"/> do, as AutoCAD's
    /// <c>HighlightOverrule</c>. The app's own highlight of a selection does not ask it.
    /// </summary>
    public abstract class HighlightOverrule : Overrule
    {
        /// <summary>Makes an overrule, which does nothing until it is added.</summary>
        protected HighlightOverrule() { }

        /// <summary>Highlights an entity.</summary>
        /// <param name="entity">The entity.</param>
        /// <param name="subId">The part; <see cref="FullSubentityPath.Null"/> for all of it.</param>
        /// <param name="highlightAll">False.</param>
        public virtual void Highlight(Entity entity, FullSubentityPath subId, bool highlightAll)
        {
            if (Overruled.Next(this, entity) is { } next)
            {
                next.Highlight(entity, subId, highlightAll);
            }
            else
            {
                ArgumentNullException.ThrowIfNull(entity);
                entity.Highlighted(true);
            }
        }

        /// <summary>Takes the highlight of an entity away.</summary>
        /// <param name="entity">The entity.</param>
        /// <param name="subId">The part.</param>
        /// <param name="highlightAll">False.</param>
        public virtual void Unhighlight(Entity entity, FullSubentityPath subId, bool highlightAll)
        {
            if (Overruled.Next(this, entity) is { } next)
            {
                next.Unhighlight(entity, subId, highlightAll);
            }
            else
            {
                ArgumentNullException.ThrowIfNull(entity);
                entity.Highlighted(false);
            }
        }

        /// <inheritdoc/>
        public sealed override void SetCustomFilter() => FilterByCustom();

        /// <inheritdoc/>
        public sealed override void SetExtensionDictionaryEntryFilter(string entryName) => FilterByEntry(entryName);

        /// <inheritdoc/>
        public sealed override void SetIdFilter(ObjectId[] ids) => FilterByIds(ids);

        /// <inheritdoc/>
        public sealed override void SetNoFilter() => FilterByNone();

        /// <inheritdoc/>
        public sealed override void SetXDataFilter(string registeredApplicationName) =>
            FilterByXData(registeredApplicationName);
    }

    /// <summary>
    /// Whether an entity is shown, as AutoCAD's <c>VisibilityOverrule</c>: <see cref="Entity.Visible"/> answers what it
    /// says, and one it says is <see cref="DatabaseServices.Visibility.Invisible"/> is not drawn. It is still selected.
    /// </summary>
    public abstract class VisibilityOverrule : Overrule
    {
        /// <summary>Makes an overrule, which does nothing until it is added.</summary>
        protected VisibilityOverrule() { }

        /// <summary>Gets whether an entity is shown.</summary>
        /// <param name="entity">The entity.</param>
        /// <returns>The base gives the entity's own.</returns>
        public virtual Visibility Visibility(Entity entity)
        {
            if (Overruled.Next(this, entity) is { } next)
            {
                return next.Visibility(entity);
            }

            ArgumentNullException.ThrowIfNull(entity);
            return entity.VisibleOwn ? DatabaseServices.Visibility.Visible : DatabaseServices.Visibility.Invisible;
        }

        /// <summary>Sets whether an entity is shown.</summary>
        /// <param name="entity">The entity.</param>
        /// <param name="newVal">The visibility.</param>
        /// <param name="doSubents">True.</param>
        public virtual void SetVisibility(Entity entity, Visibility newVal, bool doSubents)
        {
            if (Overruled.Next(this, entity) is { } next)
            {
                next.SetVisibility(entity, newVal, doSubents);
            }
            else
            {
                ArgumentNullException.ThrowIfNull(entity);
                entity.VisibleOwn = newVal == DatabaseServices.Visibility.Visible;
            }
        }

        /// <inheritdoc/>
        public sealed override void SetCustomFilter() => FilterByCustom();

        /// <inheritdoc/>
        public sealed override void SetExtensionDictionaryEntryFilter(string entryName) => FilterByEntry(entryName);

        /// <inheritdoc/>
        public sealed override void SetIdFilter(ObjectId[] ids) => FilterByIds(ids);

        /// <inheritdoc/>
        public sealed override void SetNoFilter() => FilterByNone();

        /// <inheritdoc/>
        public sealed override void SetXDataFilter(string registeredApplicationName) =>
            FilterByXData(registeredApplicationName);
    }
}
