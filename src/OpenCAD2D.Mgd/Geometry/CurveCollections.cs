using System;
using System.Collections;
using System.Collections.Generic;

namespace OpenCAD2D.Geometry
{
    /// <summary>A list of curves of the plane, as AutoCAD's <c>Curve2dCollection</c>. A curve is found as the same object, not one alike.</summary>
    public sealed class Curve2dCollection : IList, IDisposable
    {
        private readonly List<Curve2d> _items = new();

        /// <summary>Makes an empty list.</summary>
        public Curve2dCollection() { }

        /// <summary>Gets how many there are.</summary>
        public int Count => _items.Count;

        /// <summary>Gets false.</summary>
        public bool IsFixedSize => false;

        /// <summary>Gets false.</summary>
        public bool IsReadOnly => false;

        bool ICollection.IsSynchronized => false;

        object ICollection.SyncRoot => this;

        /// <summary>Gets or sets one.</summary>
        /// <param name="index">Its place, from 0.</param>
        public Curve2d this[int index]
        {
            get => _items[index];
            set => _items[index] = value;
        }

        object IList.this[int index]
        {
            get => _items[index];
            set => _items[index] = (Curve2d)value;
        }

        /// <summary>Puts one at the end.</summary>
        /// <param name="value">The one.</param>
        /// <returns>Its place.</returns>
        public int Add(Curve2d value)
        {
            _items.Add(value);
            return _items.Count - 1;
        }

        /// <summary>Puts one before the one at a place.</summary>
        /// <param name="index">The place.</param>
        /// <param name="value">The one.</param>
        public void Insert(int index, Curve2d value) => _items.Insert(index, value);

        /// <summary>Takes one out, where it is there.</summary>
        /// <param name="value">The one.</param>
        public void Remove(Curve2d value) => _items.Remove(value);

        /// <summary>Takes the one at a place out.</summary>
        /// <param name="index">The place.</param>
        public void RemoveAt(int index) => _items.RemoveAt(index);

        /// <summary>Takes all out.</summary>
        public void Clear() => _items.Clear();

        /// <summary>Whether this very object is in the list.</summary>
        /// <param name="value">The one.</param>
        /// <returns>True where it is.</returns>
        public bool Contains(Curve2d value) => _items.Contains(value);

        /// <summary>Where this very object is.</summary>
        /// <param name="value">The one.</param>
        /// <returns>Its place, or -1.</returns>
        public int IndexOf(Curve2d value) => _items.IndexOf(value);

        /// <summary>Copies the list into an array.</summary>
        /// <param name="array">The array.</param>
        /// <param name="index">The place of the first in it.</param>
        public void CopyTo(Curve2d[] array, int index) => _items.CopyTo(array, index);

        /// <summary>Walks the list.</summary>
        /// <returns>An enumerator.</returns>
        public IEnumerator GetEnumerator() => _items.GetEnumerator();

        /// <summary>There is nothing unmanaged to give up.</summary>
        public void Dispose() => GC.SuppressFinalize(this);

        void ICollection.CopyTo(Array array, int index) => ((ICollection)_items).CopyTo(array, index);

        int IList.Add(object value) => Add((Curve2d)value);

        bool IList.Contains(object value) => value is Curve2d item && Contains(item);

        int IList.IndexOf(object value) => value is Curve2d item ? IndexOf(item) : -1;

        void IList.Insert(int index, object value) => Insert(index, (Curve2d)value);

        void IList.Remove(object value)
        {
            if (value is Curve2d item)
            {
                Remove(item);
            }
        }
    }

    /// <summary>A list of curves of space, as AutoCAD's <c>Curve3dCollection</c>. A curve is found as the same object, not one alike.</summary>
    public sealed class Curve3dCollection : IList, IDisposable
    {
        private readonly List<Curve3d> _items = new();

        /// <summary>Makes an empty list.</summary>
        public Curve3dCollection() { }

        /// <summary>Gets how many there are.</summary>
        public int Count => _items.Count;

        /// <summary>Gets false.</summary>
        public bool IsFixedSize => false;

        /// <summary>Gets false.</summary>
        public bool IsReadOnly => false;

        bool ICollection.IsSynchronized => false;

        object ICollection.SyncRoot => this;

        /// <summary>Gets or sets one.</summary>
        /// <param name="index">Its place, from 0.</param>
        public Curve3d this[int index]
        {
            get => _items[index];
            set => _items[index] = value;
        }

        object IList.this[int index]
        {
            get => _items[index];
            set => _items[index] = (Curve3d)value;
        }

        /// <summary>Puts one at the end.</summary>
        /// <param name="value">The one.</param>
        /// <returns>Its place.</returns>
        public int Add(Curve3d value)
        {
            _items.Add(value);
            return _items.Count - 1;
        }

        /// <summary>Puts one before the one at a place.</summary>
        /// <param name="index">The place.</param>
        /// <param name="value">The one.</param>
        public void Insert(int index, Curve3d value) => _items.Insert(index, value);

        /// <summary>Takes one out, where it is there.</summary>
        /// <param name="value">The one.</param>
        public void Remove(Curve3d value) => _items.Remove(value);

        /// <summary>Takes the one at a place out.</summary>
        /// <param name="index">The place.</param>
        public void RemoveAt(int index) => _items.RemoveAt(index);

        /// <summary>Takes all out.</summary>
        public void Clear() => _items.Clear();

        /// <summary>Whether this very object is in the list.</summary>
        /// <param name="value">The one.</param>
        /// <returns>True where it is.</returns>
        public bool Contains(Curve3d value) => _items.Contains(value);

        /// <summary>Where this very object is.</summary>
        /// <param name="value">The one.</param>
        /// <returns>Its place, or -1.</returns>
        public int IndexOf(Curve3d value) => _items.IndexOf(value);

        /// <summary>Copies the list into an array.</summary>
        /// <param name="array">The array.</param>
        /// <param name="index">The place of the first in it.</param>
        public void CopyTo(Curve3d[] array, int index) => _items.CopyTo(array, index);

        /// <summary>Walks the list.</summary>
        /// <returns>An enumerator.</returns>
        public IEnumerator GetEnumerator() => _items.GetEnumerator();

        /// <summary>There is nothing unmanaged to give up.</summary>
        public void Dispose() => GC.SuppressFinalize(this);

        void ICollection.CopyTo(Array array, int index) => ((ICollection)_items).CopyTo(array, index);

        int IList.Add(object value) => Add((Curve3d)value);

        bool IList.Contains(object value) => value is Curve3d item && Contains(item);

        int IList.IndexOf(object value) => value is Curve3d item ? IndexOf(item) : -1;

        void IList.Insert(int index, object value) => Insert(index, (Curve3d)value);

        void IList.Remove(object value)
        {
            if (value is Curve3d item)
            {
                Remove(item);
            }
        }
    }

    /// <summary>A list of lines of the plane, as AutoCAD's <c>Line2dCollection</c>. A curve is found as the same object, not one alike.</summary>
    public sealed class Line2dCollection : IList
    {
        private readonly List<Line2d> _items = new();

        /// <summary>Makes an empty list.</summary>
        public Line2dCollection() { }

        /// <summary>Gets how many there are.</summary>
        public int Count => _items.Count;

        bool IList.IsFixedSize => false;

        bool IList.IsReadOnly => false;

        bool ICollection.IsSynchronized => false;

        object ICollection.SyncRoot => this;

        /// <summary>Gets or sets one.</summary>
        /// <param name="index">Its place, from 0.</param>
        public Line2d this[int index]
        {
            get => _items[index];
            set => _items[index] = value;
        }

        object IList.this[int index]
        {
            get => _items[index];
            set => _items[index] = (Line2d)value;
        }

        /// <summary>Puts one at the end.</summary>
        /// <param name="value">The one.</param>
        /// <returns>Its place.</returns>
        public int Add(Line2d value)
        {
            _items.Add(value);
            return _items.Count - 1;
        }

        /// <summary>Puts one before the one at a place.</summary>
        /// <param name="index">The place.</param>
        /// <param name="value">The one.</param>
        public void Insert(int index, Line2d value) => _items.Insert(index, value);

        /// <summary>Takes one out, where it is there.</summary>
        /// <param name="value">The one.</param>
        public void Remove(Line2d value) => _items.Remove(value);

        /// <summary>Takes the one at a place out.</summary>
        /// <param name="index">The place.</param>
        public void RemoveAt(int index) => _items.RemoveAt(index);

        /// <summary>Takes all out.</summary>
        public void Clear() => _items.Clear();

        /// <summary>Whether this very object is in the list.</summary>
        /// <param name="value">The one.</param>
        /// <returns>True where it is.</returns>
        public bool Contains(Line2d value) => _items.Contains(value);

        /// <summary>Where this very object is.</summary>
        /// <param name="value">The one.</param>
        /// <returns>Its place, or -1.</returns>
        public int IndexOf(Line2d value) => _items.IndexOf(value);

        /// <summary>Copies the list into an array.</summary>
        /// <param name="array">The array.</param>
        /// <param name="index">The place of the first in it.</param>
        public void CopyTo(Line2d[] array, int index) => _items.CopyTo(array, index);

        /// <summary>Walks the list.</summary>
        /// <returns>An enumerator.</returns>
        public IEnumerator GetEnumerator() => _items.GetEnumerator();

        void ICollection.CopyTo(Array array, int index) => ((ICollection)_items).CopyTo(array, index);

        int IList.Add(object value) => Add((Line2d)value);

        bool IList.Contains(object value) => value is Line2d item && Contains(item);

        int IList.IndexOf(object value) => value is Line2d item ? IndexOf(item) : -1;

        void IList.Insert(int index, object value) => Insert(index, (Line2d)value);

        void IList.Remove(object value)
        {
            if (value is Line2d item)
            {
                Remove(item);
            }
        }
    }
}
