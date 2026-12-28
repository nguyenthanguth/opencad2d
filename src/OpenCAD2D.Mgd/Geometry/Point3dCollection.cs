using System;
using System.Collections;
using System.Collections.Generic;
using OpenCAD2D.Runtime;

namespace OpenCAD2D.Geometry
{
    /// <summary>A list of points, as AutoCAD's <c>Point3dCollection</c>.</summary>
    /// <remarks>
    /// A point is found by <see cref="Tolerance.Global"/>: one 1e-11 away is found. Setting and removing at
    /// <see cref="Count"/> itself do nothing, as in AutoCAD; further out they throw. A <c>foreach</c> sees what is added while
    /// it runs.
    /// </remarks>
    public sealed class Point3dCollection : DisposableWrapper, IList
    {
        private List<Point3d> _points = new();

        /// <summary>Makes an empty list.</summary>
        public Point3dCollection() { }

        /// <summary>Makes a list of points.</summary>
        /// <param name="values">The points, copied.</param>
        public Point3dCollection(Point3d[] values)
        {
            foreach (Point3d value in values)
            {
                _points.Add(value);
            }
        }

        /// <summary>Gets how many points there are.</summary>
        public int Count => Points.Count;

        bool IList.IsFixedSize => false;

        bool IList.IsReadOnly => false;

        bool ICollection.IsSynchronized => false;

        object ICollection.SyncRoot => null;

        // AutoCAD 2021 throws NullReferenceException at a list disposed of.
        private List<Point3d> Points => _points ?? throw new NullReferenceException();

        /// <summary>Gets or sets a point.</summary>
        /// <param name="index">Its place, from 0.</param>
        /// <exception cref="ArgumentOutOfRangeException">Outside the list.</exception>
        public Point3d this[int index]
        {
            get
            {
                // AutoCAD 2021 reads its empty list's first place as no list at all.
                if (index == 0 && Points.Count == 0)
                {
                    throw new NullReferenceException();
                }

                return Points[index];
            }
            set
            {
                if (index != Points.Count)
                {
                    Points[index] = value;
                }
            }
        }

        object IList.this[int index]
        {
            get => this[index];
            set => this[index] = Given(value);
        }

        /// <summary>Puts a point at the end.</summary>
        /// <param name="value">The point.</param>
        /// <returns>Its place.</returns>
        public int Add(Point3d value)
        {
            Points.Add(value);
            return _points.Count - 1;
        }

        /// <summary>Puts a point at a place, moving those from there on.</summary>
        /// <param name="index">The place, 0 to <see cref="Count"/>.</param>
        /// <param name="value">The point.</param>
        public void Insert(int index, Point3d value) => Points.Insert(index, value);

        /// <summary>Takes out the first point equal to one.</summary>
        /// <param name="value">The point.</param>
        /// <exception cref="ArgumentException">Where there is none.</exception>
        public void Remove(Point3d value)
        {
            int index = IndexOf(value);
            if (index < 0)
            {
                throw new ArgumentException("The point is not in the collection.", nameof(value));
            }

            _points.RemoveAt(index);
        }

        /// <summary>Takes out the point at a place.</summary>
        /// <param name="index">The place.</param>
        public void RemoveAt(int index)
        {
            if (index != Points.Count)
            {
                _points.RemoveAt(index);
            }
        }

        /// <summary>Takes out every point.</summary>
        public void Clear() => Points.Clear();

        /// <summary>Whether a point equal to one is in the list.</summary>
        /// <param name="value">The point.</param>
        /// <returns>True where it is.</returns>
        public bool Contains(Point3d value) => IndexOf(value) >= 0;

        /// <summary>The place of the first point equal to one.</summary>
        /// <param name="value">The point.</param>
        /// <returns>The place; -1 where there is none.</returns>
        public int IndexOf(Point3d value)
        {
            List<Point3d> points = Points;
            for (int i = 0; i < points.Count; i++)
            {
                if (points[i] == value)
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>Writes the points into an array.</summary>
        /// <param name="array">Where to.</param>
        /// <param name="index">The place of the first.</param>
        public void CopyTo(Point3d[] array, int index)
        {
            List<Point3d> points = Points;
            for (int i = 0; i < points.Count; i++)
            {
                array[index + i] = points[i];
            }
        }

        void ICollection.CopyTo(Array array, int index)
        {
            List<Point3d> points = Points;
            for (int i = 0; i < points.Count; i++)
            {
                array.SetValue(points[i], index + i);
            }
        }

        int IList.Add(object value) => Add(Given(value));

        bool IList.Contains(object value) => Contains(Given(value));

        int IList.IndexOf(object value) => IndexOf(Given(value));

        void IList.Insert(int index, object value) => Insert(index, Given(value));

        void IList.Remove(object value) => Remove(Given(value));

        /// <summary>Walks through the points.</summary>
        /// <returns>The walker; its <see cref="IEnumerator.Current"/> outside the list throws.</returns>
        public IEnumerator GetEnumerator() => new Point3dCollectionEnumerator(this);

        /// <summary>Gives the list up: what is asked of it afterwards throws.</summary>
        /// <param name="A_0">True where the tool disposes of it.</param>
        protected override void Dispose(bool A_0)
        {
            _points = null;
            base.Dispose(A_0);
        }

        // AutoCAD 2021 throws NullReferenceException for what is not a point.
        private static Point3d Given(object value) =>
            value is Point3d point ? point : throw new NullReferenceException();

        private sealed class Point3dCollectionEnumerator : IEnumerator
        {
            private readonly Point3dCollection _list;
            private int _at = -1;

            internal Point3dCollectionEnumerator(Point3dCollection list) => _list = list;

            public object Current => _at >= 0 && _at < _list.Count ? _list[_at] : throw new InvalidOperationException();

            public bool MoveNext() => ++_at < _list.Count;

            public void Reset() => _at = -1;
        }
    }
}
