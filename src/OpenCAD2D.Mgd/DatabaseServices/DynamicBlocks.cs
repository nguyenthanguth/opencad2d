using System;
using System.Collections;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;
using Point2d = OpenCAD2D.Geometry.Point2d;
using Point3d = OpenCAD2D.Geometry.Point3d;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>The properties of a dynamic block reference, as AutoCAD's <c>DynamicBlockReferencePropertyCollection</c>.</summary>
    public sealed class DynamicBlockReferencePropertyCollection : DisposableWrapper, ICollection
    {
        private readonly DynamicBlockReferenceProperty[] _properties;

        internal DynamicBlockReferencePropertyCollection(BlockReference reference) =>
            _properties = Enumerable
                .Range(0, reference.DynamicProperties().Count)
                .Select(i => new DynamicBlockReferenceProperty(reference, i))
                .ToArray();

        /// <summary>Gets how many properties there are.</summary>
        public int Count => _properties.Length;

        /// <summary>Gets a property.</summary>
        /// <param name="index">Which, from 0.</param>
        /// <returns>The property.</returns>
        public DynamicBlockReferenceProperty this[int index] => _properties[index];

        bool ICollection.IsSynchronized => false;

        object ICollection.SyncRoot => this;

        /// <summary>Copies the properties into an array.</summary>
        /// <param name="array">Where.</param>
        /// <param name="index">From which place of it.</param>
        public void CopyTo(DynamicBlockReferenceProperty[] array, int index) => _properties.CopyTo(array, index);

        void ICollection.CopyTo(Array array, int index) => _properties.CopyTo(array, index);

        /// <summary>Walks the properties.</summary>
        /// <returns>The walker.</returns>
        public IEnumerator GetEnumerator() => _properties.GetEnumerator();
    }

    /// <summary>
    /// One property of a dynamic block reference, as AutoCAD's <c>DynamicBlockReferenceProperty</c>: a length, an angle, a
    /// flip, a visibility state or a lookup, read and set.
    /// </summary>
    public sealed class DynamicBlockReferenceProperty
    {
        private readonly BlockReference _reference;
        private readonly int _index;

        internal DynamicBlockReferenceProperty(BlockReference reference, int index)
        {
            _reference = reference;
            _index = index;
        }

        // Read anew each time: setting a property gives the reference another anonymous copy and other values.
        private DxfDynamicBlockReferenceProperty Now => _reference.DynamicProperties()[_index];

        /// <summary>Gets the id of the reference's block.</summary>
        public ObjectId BlockId => _reference.BlockTableRecord;

        /// <summary>Gets the name.</summary>
        public string PropertyName => Now.PropertyName;

        /// <summary>Gets the words that describe it.</summary>
        public string Description => Now.Description ?? string.Empty;

        /// <summary>Gets the DXF group code of its value: 1 real, 3 whole number, 5 words, 12 point.</summary>
        public short PropertyTypeCode => Now.PropertyTypeCode;

        /// <summary>Gets what the value measures.</summary>
        public DynamicBlockReferencePropertyUnitsType UnitsType =>
            (DynamicBlockReferencePropertyUnitsType)Now.UnitsType;

        /// <summary>Gets whether it is read only.</summary>
        public bool ReadOnly => Now.ReadOnly;

        /// <summary>Gets whether the Properties palette shows it.</summary>
        public bool Show => Now.Show;

        /// <summary>Gets whether it is of the visibility state shown.</summary>
        public bool VisibleInCurrentVisibilityState => Now.VisibleInCurrentVisibilityState;

        /// <summary>Gets or sets the value: a double, a short, a string, a <c>Point2d</c> or a <c>Point3d</c>.</summary>
        /// <exception cref="Runtime.Exception">
        /// eSetFailed for a property read only, eInvalidInput for a value of another type or one the block does not take.
        /// </exception>
        public object Value
        {
            get => Ours(Now.Value);
            set
            {
                // AutoCAD 2021 throws this, not ArgumentNullException, for no value.
                if (value == null)
                {
                    throw new NullReferenceException();
                }

                DxfDynamicBlockReferenceProperty now = Now;

                if (now.ReadOnly)
                {
                    throw new Exception(ErrorStatus.SetFailed);
                }

                object given = Theirs(value);

                if (now.Value != null && given.GetType() != now.Value.GetType())
                {
                    throw new Exception(ErrorStatus.InvalidInput);
                }

                _reference.Rewrite(_ => Now.Value = given);
            }
        }

        /// <summary>Gets the values the property takes, where it takes some only.</summary>
        /// <returns>The values.</returns>
        public object[] GetAllowedValues() => Now.GetAllowedValues().Select(Ours).ToArray();

        private static object Ours(object value) =>
            value switch
            {
                // A zero with a sign reads as zero.
                GeoPoint3 point => new Point3d(point.X + 0.0, point.Y + 0.0, point.Z + 0.0),
                GeoPoint2 point => new Point2d(point.X + 0.0, point.Y + 0.0),
                _ => value,
            };

        private static object Theirs(object value) =>
            value switch
            {
                Point3d point => Wrapping.To(point),
                Point2d point => Wrapping.To(point),
                _ => value,
            };
    }
}
