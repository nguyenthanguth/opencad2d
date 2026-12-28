using System;
using System.Collections;
using System.Collections.Generic;

namespace OpenCAD2D.Colors
{
    /// <summary>A list of transparencies, as AutoCAD's <c>TransparencyCollection</c>.</summary>
    public class TransparencyCollection : IList
    {
        /// <summary>The room a list made without one has.</summary>
        public const int DefaultSize = 10;

        private readonly List<Transparency> _items;

        /// <summary>Makes an empty list with room for 10.</summary>
        public TransparencyCollection()
            : this(DefaultSize) { }

        /// <summary>Makes an empty list.</summary>
        /// <param name="capacity">The room it has.</param>
        public TransparencyCollection(int capacity) =>
            _items = capacity < 0 ? throw new OverflowException() : new List<Transparency>(capacity);

        /// <summary>Makes a list of the transparencies given.</summary>
        /// <param name="values">The transparencies.</param>
        public TransparencyCollection(Transparency[] values)
            : this(values.Length) => _items.AddRange(values);

        /// <summary>Gets or sets the room of the list, not less than <see cref="Count"/>.</summary>
        public virtual int Capacity
        {
            get => _items.Capacity;
            set => _items.Capacity = value;
        }

        /// <summary>Gets how many transparencies the list has.</summary>
        public virtual int Count => _items.Count;

        /// <summary>Gets false: the list grows.</summary>
        public virtual bool IsFixedSize => false;

        /// <summary>Gets false: the list can be changed.</summary>
        public virtual bool IsReadOnly => false;

        /// <summary>Gets false: two threads must not use the list at once.</summary>
        public virtual bool IsSynchronized => false;

        /// <summary>Gets the list itself.</summary>
        public virtual object SyncRoot => this;

        /// <summary>Gets or sets a transparency.</summary>
        /// <param name="index">Which, from 0.</param>
        public virtual Transparency this[int index]
        {
            get => _items[index];
            set => _items[index] = value;
        }

        /// <summary>Adds a transparency at the end.</summary>
        /// <param name="value">The transparency.</param>
        /// <returns>Where it is.</returns>
        public virtual int Add(Transparency value)
        {
            _items.Add(value);
            return _items.Count - 1;
        }

        /// <summary>Adds transparencies at the end.</summary>
        /// <param name="range">The transparencies.</param>
        public virtual void AddRange(Transparency[] range) =>
            _items.AddRange(range ?? throw new ArgumentNullException(nameof(range)));

        /// <summary>Takes every transparency away.</summary>
        public virtual void Clear() => _items.Clear();

        /// <summary>Gets whether the list has the transparency.</summary>
        /// <param name="value">The transparency.</param>
        /// <returns>True when it has.</returns>
        public virtual bool Contains(Transparency value) => _items.Contains(value);

        /// <summary>Copies the transparencies into an array.</summary>
        /// <param name="array">The array.</param>
        /// <param name="index">Where in the array the first goes.</param>
        public virtual void CopyTo(Transparency[] array, int index) => _items.CopyTo(array, index);

        /// <summary>Gives what walks the list.</summary>
        /// <returns>The walker.</returns>
        public virtual TransparencyCollectionEnumerator GetEnumerator() => new TransparencyCollectionEnumerator(this);

        /// <summary>Gives where the transparency is first; -1 when the list has it not.</summary>
        /// <param name="value">The transparency.</param>
        /// <returns>The place.</returns>
        public virtual int IndexOf(Transparency value) => _items.IndexOf(value);

        /// <summary>Puts a transparency at a place.</summary>
        /// <param name="index">The place.</param>
        /// <param name="value">The transparency.</param>
        public virtual void Insert(int index, Transparency value) => _items.Insert(index, value);

        /// <summary>
        /// Takes the first of the transparency away; one the list has not is an <see cref="ArgumentOutOfRangeException"/>, as in
        /// AutoCAD 2021.
        /// </summary>
        /// <param name="value">The transparency.</param>
        public virtual void Remove(Transparency value) => _items.RemoveAt(_items.IndexOf(value));

        /// <summary>Takes the transparency at a place away.</summary>
        /// <param name="index">The place.</param>
        public virtual void RemoveAt(int index) => _items.RemoveAt(index);

        /// <summary>Gives the transparencies as an array.</summary>
        /// <returns>The array.</returns>
        public virtual Transparency[] ToArray() => _items.ToArray();

        /// <summary>Takes the room nothing is in away.</summary>
        public virtual void TrimToSize() => _items.Capacity = _items.Count;

        object IList.this[int index]
        {
            get => this[index];
            set => this[index] = (Transparency)value;
        }

        int IList.Add(object value) => Add((Transparency)value);

        bool IList.Contains(object value) => value is Transparency item && Contains(item);

        int IList.IndexOf(object value) => value is Transparency item ? IndexOf(item) : -1;

        void IList.Insert(int index, object value) => Insert(index, (Transparency)value);

        void IList.Remove(object value) => Remove((Transparency)value);

        void ICollection.CopyTo(Array array, int index) => ((ICollection)_items).CopyTo(array, index);

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    /// <summary>Walks a <see cref="TransparencyCollection"/>; the list may grow while it is walked.</summary>
    public sealed class TransparencyCollectionEnumerator : IEnumerator
    {
        private readonly TransparencyCollection _list;
        private int _at = -1;

        /// <summary>Makes a walker before the first transparency of a list.</summary>
        /// <param name="col">The list.</param>
        public TransparencyCollectionEnumerator(TransparencyCollection col) => _list = col;

        /// <summary>Gets the transparency the walker is at.</summary>
        public Transparency Current => _list[_at];

        object IEnumerator.Current => Current;

        /// <summary>Goes to the next transparency.</summary>
        /// <returns>True when there is one.</returns>
        public bool MoveNext()
        {
            _at = Math.Min(_at + 1, _list.Count);
            return _at < _list.Count;
        }

        /// <summary>Goes back before the first transparency.</summary>
        public void Reset() => _at = -1;
    }
}
