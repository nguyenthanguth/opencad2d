using System;
using System.Collections;
using System.Collections.Generic;

namespace OpenCAD2D.Colors
{
    /// <summary>A list of colours, as AutoCAD's <c>EntityColorCollection</c>.</summary>
    public class EntityColorCollection : IList
    {
        /// <summary>The room a list made without one has.</summary>
        public const int DefaultSize = 10;

        private readonly List<EntityColor> _items;

        /// <summary>Makes an empty list with room for 10.</summary>
        public EntityColorCollection()
            : this(DefaultSize) { }

        /// <summary>Makes an empty list.</summary>
        /// <param name="capacity">The room it has.</param>
        public EntityColorCollection(int capacity) =>
            _items = capacity < 0 ? throw new OverflowException() : new List<EntityColor>(capacity);

        /// <summary>Makes a list of the colours given.</summary>
        /// <param name="values">The colours.</param>
        public EntityColorCollection(EntityColor[] values)
            : this(values.Length) => _items.AddRange(values);

        /// <summary>Gets or sets the room of the list, not less than <see cref="Count"/>.</summary>
        public virtual int Capacity
        {
            get => _items.Capacity;
            set => _items.Capacity = value;
        }

        /// <summary>Gets how many colours the list has.</summary>
        public virtual int Count => _items.Count;

        /// <summary>Gets false: the list grows.</summary>
        public virtual bool IsFixedSize => false;

        /// <summary>Gets false: the list can be changed.</summary>
        public virtual bool IsReadOnly => false;

        /// <summary>Gets false: two threads must not use the list at once.</summary>
        public virtual bool IsSynchronized => false;

        /// <summary>Gets the list itself.</summary>
        public virtual object SyncRoot => this;

        /// <summary>Gets or sets a colour.</summary>
        /// <param name="index">Which, from 0.</param>
        public virtual EntityColor this[int index]
        {
            get => _items[index];
            set => _items[index] = value;
        }

        /// <summary>Adds a colour at the end.</summary>
        /// <param name="value">The colour.</param>
        /// <returns>Where it is.</returns>
        public virtual int Add(EntityColor value)
        {
            _items.Add(value);
            return _items.Count - 1;
        }

        /// <summary>Adds colours at the end.</summary>
        /// <param name="range">The colours.</param>
        public virtual void AddRange(EntityColor[] range) =>
            _items.AddRange(range ?? throw new ArgumentNullException(nameof(range)));

        /// <summary>Takes every colour away.</summary>
        public virtual void Clear() => _items.Clear();

        /// <summary>Gets whether the list has the colour.</summary>
        /// <param name="value">The colour.</param>
        /// <returns>True when it has.</returns>
        public virtual bool Contains(EntityColor value) => _items.Contains(value);

        /// <summary>Copies the colours into an array.</summary>
        /// <param name="array">The array.</param>
        /// <param name="index">Where in the array the first goes.</param>
        public virtual void CopyTo(EntityColor[] array, int index) => _items.CopyTo(array, index);

        /// <summary>Gives what walks the list.</summary>
        /// <returns>The walker.</returns>
        public virtual EntityColorCollectionEnumerator GetEnumerator() => new EntityColorCollectionEnumerator(this);

        /// <summary>Gives where the colour is first; -1 when the list has it not.</summary>
        /// <param name="value">The colour.</param>
        /// <returns>The place.</returns>
        public virtual int IndexOf(EntityColor value) => _items.IndexOf(value);

        /// <summary>Puts a colour at a place.</summary>
        /// <param name="index">The place.</param>
        /// <param name="value">The colour.</param>
        public virtual void Insert(int index, EntityColor value) => _items.Insert(index, value);

        /// <summary>
        /// Takes the first of the colour away; one the list has not is an <see cref="ArgumentOutOfRangeException"/>, as in
        /// AutoCAD 2021.
        /// </summary>
        /// <param name="value">The colour.</param>
        public virtual void Remove(EntityColor value) => _items.RemoveAt(_items.IndexOf(value));

        /// <summary>Takes the colour at a place away.</summary>
        /// <param name="index">The place.</param>
        public virtual void RemoveAt(int index) => _items.RemoveAt(index);

        /// <summary>Gives the colours as an array.</summary>
        /// <returns>The array.</returns>
        public virtual EntityColor[] ToArray() => _items.ToArray();

        /// <summary>Takes the room nothing is in away.</summary>
        public virtual void TrimToSize() => _items.Capacity = _items.Count;

        object IList.this[int index]
        {
            get => this[index];
            set => this[index] = (EntityColor)value;
        }

        int IList.Add(object value) => Add((EntityColor)value);

        bool IList.Contains(object value) => value is EntityColor item && Contains(item);

        int IList.IndexOf(object value) => value is EntityColor item ? IndexOf(item) : -1;

        void IList.Insert(int index, object value) => Insert(index, (EntityColor)value);

        void IList.Remove(object value) => Remove((EntityColor)value);

        void ICollection.CopyTo(Array array, int index) => ((ICollection)_items).CopyTo(array, index);

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    /// <summary>Walks an <see cref="EntityColorCollection"/>; the list may grow while it is walked.</summary>
    public sealed class EntityColorCollectionEnumerator : IEnumerator
    {
        private readonly EntityColorCollection _list;
        private int _at = -1;

        /// <summary>Makes a walker before the first colour of a list.</summary>
        /// <param name="col">The list.</param>
        public EntityColorCollectionEnumerator(EntityColorCollection col) => _list = col;

        /// <summary>Gets the colour the walker is at.</summary>
        public EntityColor Current => _list[_at];

        object IEnumerator.Current => Current;

        /// <summary>Goes to the next colour.</summary>
        /// <returns>True when there is one.</returns>
        public bool MoveNext()
        {
            _at = Math.Min(_at + 1, _list.Count);
            return _at < _list.Count;
        }

        /// <summary>Goes back before the first colour.</summary>
        public void Reset() => _at = -1;
    }
}
