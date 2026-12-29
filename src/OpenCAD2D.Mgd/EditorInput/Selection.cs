using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;

namespace OpenCAD2D.EditorInput
{
    /// <summary>
    /// Where a pick, a window or a fence met an object, as AutoCAD's <c>PickPointDescriptor</c>: a line, given by a point of
    /// it and its direction, in world coordinates. A pick is the line of sight through the point picked, (0,0,1) seen from
    /// above.
    /// </summary>
    public struct PickPointDescriptor
    {
        private readonly PickPointKind _kind;
        private readonly Point3d _point;
        private readonly Vector3d _direction;

        /// <summary>Makes a descriptor.</summary>
        /// <param name="kind">Whether the line is infinite, a ray or a segment.</param>
        /// <param name="pointOnLine">A point of the line.</param>
        /// <param name="direction">The direction of the line.</param>
        public PickPointDescriptor(PickPointKind kind, Point3d pointOnLine, Vector3d direction)
        {
            _kind = kind;
            _point = pointOnLine;
            _direction = direction;
        }

        /// <summary>Gets the kind of the line.</summary>
        public PickPointKind Kind => _kind;

        /// <summary>Gets a point of the line.</summary>
        public Point3d PointOnLine => _point;

        /// <summary>Gets the direction of the line.</summary>
        public Vector3d Direction => _direction;

        /// <summary>Whether two are of one kind, with equal points and directions.</summary>
        /// <param name="a">A descriptor.</param>
        /// <returns>True where they are.</returns>
        public bool IsEqualTo(PickPointDescriptor a) =>
            _kind == a._kind && _point.IsEqualTo(a._point) && _direction.IsEqualTo(a._direction);

        /// <summary>Whether two are of one kind, with points and directions equal within a tolerance.</summary>
        /// <param name="a">A descriptor.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>True where they are.</returns>
        public bool IsEqualTo(PickPointDescriptor a, Tolerance tolerance) =>
            _kind == a._kind && _point.IsEqualTo(a._point, tolerance) && _direction.IsEqualTo(a._direction, tolerance);

        /// <summary>Whether two are equal.</summary>
        /// <param name="a">A descriptor.</param>
        /// <param name="b">Another.</param>
        /// <returns>True where they are.</returns>
        public static bool operator ==(PickPointDescriptor a, PickPointDescriptor b) => a.IsEqualTo(b);

        /// <summary>Whether two differ.</summary>
        /// <param name="a">A descriptor.</param>
        /// <param name="b">Another.</param>
        /// <returns>True where they differ.</returns>
        public static bool operator !=(PickPointDescriptor a, PickPointDescriptor b) => !a.IsEqualTo(b);

        /// <summary>Whether an object is an equal descriptor.</summary>
        /// <param name="obj">The object.</param>
        /// <returns>True where it is.</returns>
        public override bool Equals(object obj) => obj is PickPointDescriptor other && IsEqualTo(other);

        /// <summary>The hash of the kind, which equal descriptors share.</summary>
        /// <returns>The hash.</returns>
        public override int GetHashCode() => (int)_kind;

        /// <summary>The descriptor as <c>(LineSegment,(1,2,0),(1,0,0))</c>.</summary>
        /// <returns>The words.</returns>
        public override string ToString() => ToString(null);

        /// <summary>The descriptor as <c>(LineSegment,(1,2,0),(1,0,0))</c>.</summary>
        /// <param name="provider">The culture of the numbers.</param>
        /// <returns>The words.</returns>
        public string ToString(IFormatProvider provider) =>
            "(" + _kind + "," + _point.ToString(provider) + "," + _direction.ToString(provider) + ")";
    }

    /// <summary>
    /// What a pick inside block references goes through, as AutoCAD's <c>SelectionDetails</c>: the references, the innermost
    /// first, and the matrix that carries the block's coordinates into the world.
    /// </summary>
    public class SelectionDetails
    {
        private readonly ObjectId[] _containers;

        internal SelectionDetails(ObjectId[] containers, Matrix3d transform)
        {
            _containers = containers;
            Transform = transform;
        }

        /// <summary>Gets the matrix of the references together.</summary>
        public Matrix3d Transform { get; }

        /// <summary>Gets the references the object is in, the innermost first.</summary>
        /// <returns>Their ids.</returns>
        public ObjectId[] GetContainers() => _containers.ToArray();

        /// <summary>The containers in brackets.</summary>
        /// <returns>The words.</returns>
        public override string ToString() => ToString(null);

        /// <summary>The containers in brackets.</summary>
        /// <param name="provider">The culture.</param>
        /// <returns>The words.</returns>
        public string ToString(IFormatProvider provider) => "(" + string.Join(",", _containers) + ")";
    }

    /// <summary>
    /// A part of an object selected by itself, as AutoCAD's <c>SelectedSubObject</c>: a face or an edge of a solid. A 2D
    /// drawing has none, so no selection gives one.
    /// </summary>
    public class SelectedSubObject
    {
        internal SelectedSubObject() { }

        /// <summary>Gets how it was picked.</summary>
        public SelectionMethod SelectionMethod { get; }

        /// <summary>Gets the marker of the graphics system: 0.</summary>
        public IntPtr GraphicsSystemMarkerPtr { get; }

        /// <summary>Gets the block references gone through; null.</summary>
        public SelectionDetails OptionalDetails { get; }

        /// <summary>The way it was picked in brackets.</summary>
        /// <returns>The words.</returns>
        public override string ToString() => ToString(null);

        /// <summary>The way it was picked in brackets.</summary>
        /// <param name="provider">The culture.</param>
        /// <returns>The words.</returns>
        public string ToString(IFormatProvider provider) => "(" + SelectionMethod + ")";
    }

    /// <summary>One object of a selection, as AutoCAD's <c>SelectedObject</c>: which, and how it was picked.</summary>
    public class SelectedObject
    {
        /// <summary>Makes one.</summary>
        /// <param name="id">The object.</param>
        /// <param name="method">How it was picked.</param>
        /// <param name="gsMarker">The marker of the graphics system.</param>
        public SelectedObject(ObjectId id, SelectionMethod method, IntPtr gsMarker)
        {
            ObjectId = id;
            SelectionMethod = method;
            GraphicsSystemMarkerPtr = gsMarker;
        }

        /// <summary>Makes one of parts of an object.</summary>
        /// <param name="id">The object.</param>
        /// <param name="subSelections">The parts.</param>
        public SelectedObject(ObjectId id, SelectedSubObject[] subSelections)
        {
            ObjectId = id;
            SelectionMethod = SelectionMethod.SubEntity;
            SubEntities = subSelections;
        }

        /// <summary>Gets the object.</summary>
        public ObjectId ObjectId { get; }

        /// <summary>Gets how it was picked.</summary>
        public SelectionMethod SelectionMethod { get; }

        /// <summary>Gets the marker of the graphics system: 0 for what a selection gives.</summary>
        public IntPtr GraphicsSystemMarkerPtr { get; }

        /// <summary>
        /// Gets the block references a pick went through, where <see cref="PromptSelectionOptions.PrepareOptionalDetails"/>
        /// asked for them; else null.
        /// </summary>
        public SelectionDetails OptionalDetails { get; internal set; }

        private SelectedSubObject[] SubEntities { get; }

        /// <summary>Gets the parts selected by themselves; null for none.</summary>
        /// <returns>The parts.</returns>
        public SelectedSubObject[] GetSubentities() => SubEntities;

        /// <summary>The object as <c>((337),Window,0,)</c>.</summary>
        /// <returns>The words.</returns>
        public override string ToString() => ToString(null);

        /// <summary>The object as <c>((337),Window,0,)</c>, with where a pick or a window met it.</summary>
        /// <param name="provider">The culture.</param>
        /// <returns>The words.</returns>
        public string ToString(IFormatProvider provider)
        {
            PickPointDescriptor[] points = Descriptors;
            return points == null ? Short : "(" + Short + string.Concat(points.Select(p => p.ToString(provider))) + ")";
        }

        internal string Short =>
            "("
            + ObjectId
            + ","
            + SelectionMethod
            + ","
            + ((long)GraphicsSystemMarkerPtr).ToString(CultureInfo.InvariantCulture)
            + ",)";

        private protected virtual PickPointDescriptor[] Descriptors => null;

        // The same object with another id and the details of a pick inside a reference.
        internal virtual SelectedObject Inside(ObjectId id) =>
            new SelectedObject(id, SelectionMethod, GraphicsSystemMarkerPtr);
    }

    /// <summary>An object picked at a point.</summary>
    public sealed class PickPointSelectedObject : SelectedObject
    {
        /// <summary>Makes one.</summary>
        /// <param name="id">The object.</param>
        /// <param name="method">How it was picked.</param>
        /// <param name="gsMarker">The marker of the graphics system.</param>
        /// <param name="descriptor">Where it was picked.</param>
        public PickPointSelectedObject(
            ObjectId id,
            SelectionMethod method,
            IntPtr gsMarker,
            PickPointDescriptor descriptor
        )
            : base(id, method, gsMarker) => PickPoint = descriptor;

        /// <summary>Gets where it was picked.</summary>
        public PickPointDescriptor PickPoint { get; }

        private protected override PickPointDescriptor[] Descriptors => new[] { PickPoint };

        internal override SelectedObject Inside(ObjectId id) =>
            new PickPointSelectedObject(id, SelectionMethod, GraphicsSystemMarkerPtr, PickPoint);
    }

    /// <summary>An object taken by a window or a crossing, box or polygon.</summary>
    public sealed class CrossingOrWindowSelectedObject : SelectedObject
    {
        private readonly PickPointDescriptor[] _points;

        /// <summary>Makes one with no points.</summary>
        /// <param name="id">The object.</param>
        /// <param name="method">How it was picked.</param>
        /// <param name="gsMarker">The marker of the graphics system.</param>
        public CrossingOrWindowSelectedObject(ObjectId id, SelectionMethod method, IntPtr gsMarker)
            : base(id, method, gsMarker) { }

        internal CrossingOrWindowSelectedObject(ObjectId id, SelectionMethod method, PickPointDescriptor[] points)
            : base(id, method, IntPtr.Zero) => _points = points;

        /// <summary>Gets the corners of the box or the points of the polygon.</summary>
        /// <returns>The points.</returns>
        /// <exception cref="ArgumentNullException">Thrown for one made with no points, as AutoCAD does.</exception>
        public PickPointDescriptor[] GetPickPoints() => _points.ToArray();

        private protected override PickPointDescriptor[] Descriptors => _points;

        internal override SelectedObject Inside(ObjectId id) =>
            new CrossingOrWindowSelectedObject(id, SelectionMethod, _points);
    }

    /// <summary>An object taken by a fence.</summary>
    public sealed class FenceSelectedObject : SelectedObject
    {
        private readonly PickPointDescriptor[] _points;

        /// <summary>Makes one.</summary>
        /// <param name="id">The object.</param>
        /// <param name="method">How it was picked.</param>
        /// <param name="gsMarker">The marker of the graphics system.</param>
        /// <param name="descriptors">Where the fence crosses it.</param>
        public FenceSelectedObject(
            ObjectId id,
            SelectionMethod method,
            IntPtr gsMarker,
            PickPointDescriptor[] descriptors
        )
            : base(id, method, gsMarker) => _points = descriptors;

        /// <summary>Gets where the fence crosses the object.</summary>
        /// <returns>The points.</returns>
        public PickPointDescriptor[] GetIntersectionPoints() => _points.ToArray();

        private protected override PickPointDescriptor[] Descriptors => _points;

        internal override SelectedObject Inside(ObjectId id) =>
            new FenceSelectedObject(id, SelectionMethod, GraphicsSystemMarkerPtr, _points);
    }

    /// <summary>
    /// The objects a selection took, in the order they were taken (a window the newest first), as AutoCAD's
    /// <c>SelectionSet</c>. Disposing empties it.
    /// </summary>
    public abstract class SelectionSet : ICollection, IDisposable
    {
        /// <summary>Makes a set.</summary>
        protected SelectionSet() { }

        /// <summary>Gets how many objects it holds.</summary>
        public abstract int Count { get; }

        /// <summary>Gets an object; null past the last.</summary>
        /// <param name="index">The place, from 0.</param>
        /// <exception cref="ArgumentOutOfRangeException">Thrown below 0.</exception>
        public abstract SelectedObject this[int index] { get; }

        /// <summary>Gets whether it is safe across threads: false.</summary>
        public virtual bool IsSynchronized => false;

        /// <summary>Gets the object to lock: null.</summary>
        public virtual object SyncRoot => null;

        /// <summary>Gets the ids of the objects in turn.</summary>
        /// <returns>The ids, the same array each time.</returns>
        public abstract ObjectId[] GetObjectIds();

        /// <summary>Gives the objects in turn.</summary>
        /// <returns>The walker.</returns>
        public abstract IEnumerator GetEnumerator();

        /// <summary>Copies the objects into an array.</summary>
        /// <param name="array">The array.</param>
        /// <param name="index">The first place written.</param>
        public void CopyTo(SelectedObject[] array, int index) => ((ICollection)this).CopyTo(array, index);

        void ICollection.CopyTo(Array array, int index)
        {
            foreach (object item in this)
            {
                array.SetValue(item, index++);
            }
        }

        /// <summary>Makes a set of objects by their ids, each as often as it is given.</summary>
        /// <param name="ids">The ids.</param>
        /// <returns>The set.</returns>
        public static SelectionSet FromObjectIds(ObjectId[] ids)
        {
            if (ids == null)
            {
                throw new NullReferenceException("No ids are given.");
            }

            return new Objects(
                ids.Select(id => new SelectedObject(id, SelectionMethod.Unavailable, IntPtr.Zero)).ToArray()
            );
        }

        /// <summary>Empties the set.</summary>
        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        /// <summary>Lets go of what the set holds.</summary>
        /// <param name="disposing">True when <see cref="Dispose()"/> calls it.</param>
        protected virtual void Dispose(bool disposing) { }

        /// <summary>The objects as <c>(((337),Window,0,)((338),Window,0,))</c>.</summary>
        /// <returns>The words.</returns>
        public override string ToString() => ToString(null);

        /// <summary>The objects as <c>(((337),Window,0,)((338),Window,0,))</c>.</summary>
        /// <param name="provider">The culture.</param>
        /// <returns>The words.</returns>
        public string ToString(IFormatProvider provider) =>
            "(" + string.Concat(this.Cast<SelectedObject>().Select(o => o.Short)) + ")";

        internal sealed class Objects : SelectionSet
        {
            private SelectedObject[] _items;
            private ObjectId[] _ids;

            internal Objects(SelectedObject[] items) => _items = items;

            public override int Count => _items?.Length ?? 0;

            public override SelectedObject this[int index] =>
                index < 0 ? throw new ArgumentOutOfRangeException(nameof(index))
                : index < Count ? _items[index]
                : null;

            public override ObjectId[] GetObjectIds() =>
                _ids ??= _items?.Select(o => o.ObjectId).ToArray()
                    ?? throw new NullReferenceException("The set is disposed.");

            public override IEnumerator GetEnumerator() => (_items ?? Array.Empty<SelectedObject>()).GetEnumerator();

            protected override void Dispose(bool disposing)
            {
                _items = null;
                _ids = null;
            }
        }
    }

    /// <summary>The answer to a question for objects: how it was answered and the objects.</summary>
    public sealed class PromptSelectionResult
    {
        internal PromptSelectionResult(PromptStatus status, SelectionSet value)
        {
            Status = status;
            Value = value;
        }

        /// <summary>Gets how it was answered: OK with objects, Error with none, Cancel for Esc.</summary>
        public PromptStatus Status { get; }

        /// <summary>Gets the objects; null where there is none.</summary>
        public SelectionSet Value { get; }

        /// <summary>The status and the objects in brackets, <c>(Error,)</c> with none.</summary>
        /// <returns>The words.</returns>
        public override string ToString() => ToString(null);

        /// <summary>The status and the objects in brackets.</summary>
        /// <param name="provider">The culture.</param>
        /// <returns>The words.</returns>
        public string ToString(IFormatProvider provider) => "(" + Status + "," + Value?.ToString(provider) + ")";
    }
}
