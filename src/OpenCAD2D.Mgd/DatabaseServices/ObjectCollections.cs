using System;
using System.Collections;
using System.Collections.Generic;
using OpenCAD2D.Runtime;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>A list of ids, as AutoCAD's <c>ObjectIdCollection</c>.</summary>
    public sealed class ObjectIdCollection : DisposableWrapper, IList
    {
        private readonly List<ObjectId> _ids = new List<ObjectId>();

        /// <summary>Makes an empty list.</summary>
        public ObjectIdCollection() { }

        /// <summary>Makes a list of ids.</summary>
        /// <param name="values">The ids.</param>
        public ObjectIdCollection(ObjectId[] values) => _ids.AddRange(values ?? throw new NullReferenceException());

        /// <summary>Gets how many ids there are.</summary>
        public int Count => _ids.Count;

        bool IList.IsReadOnly => false;

        bool IList.IsFixedSize => false;

        bool ICollection.IsSynchronized => false;

        object ICollection.SyncRoot => this;

        /// <summary>Gets or sets the id at a place.</summary>
        /// <param name="index">The place, from 0.</param>
        /// <returns>The id.</returns>
        public ObjectId this[int index]
        {
            get => _ids[index];
            set => _ids[index] = value;
        }

        object IList.this[int index]
        {
            get => this[index];
            set => this[index] = (ObjectId)value;
        }

        /// <summary>Adds an id at the end.</summary>
        /// <param name="value">The id.</param>
        /// <returns>Its place.</returns>
        public int Add(ObjectId value)
        {
            _ids.Add(value);
            return _ids.Count - 1;
        }

        /// <summary>Takes every id out.</summary>
        public void Clear() => _ids.Clear();

        /// <summary>Gets whether the list has an id.</summary>
        /// <param name="value">The id.</param>
        /// <returns>True where it has.</returns>
        public bool Contains(ObjectId value) => _ids.Contains(value);

        /// <summary>Copies the ids into an array.</summary>
        /// <param name="array">The array.</param>
        /// <param name="index">Where the first id goes.</param>
        public void CopyTo(ObjectId[] array, int index) => _ids.CopyTo(array, index);

        /// <summary>Walks the ids.</summary>
        /// <returns>The walker.</returns>
        public IEnumerator GetEnumerator() => _ids.GetEnumerator();

        /// <summary>Gets the place of an id; -1 where the list has it not.</summary>
        /// <param name="value">The id.</param>
        /// <returns>The place.</returns>
        public int IndexOf(ObjectId value) => _ids.IndexOf(value);

        /// <summary>Puts an id at a place, those from there on moved up.</summary>
        /// <param name="index">The place.</param>
        /// <param name="value">The id.</param>
        public void Insert(int index, ObjectId value) => _ids.Insert(index, value);

        /// <summary>Takes out the first of an id.</summary>
        /// <param name="value">The id.</param>
        public void Remove(ObjectId value) => _ids.Remove(value);

        /// <summary>Takes out the id at a place.</summary>
        /// <param name="index">The place.</param>
        public void RemoveAt(int index) => _ids.RemoveAt(index);

        int IList.Add(object value) => Add((ObjectId)value);

        bool IList.Contains(object value) => value is ObjectId id && Contains(id);

        int IList.IndexOf(object value) => value is ObjectId id ? IndexOf(id) : -1;

        void IList.Insert(int index, object value) => Insert(index, (ObjectId)value);

        void IList.Remove(object value)
        {
            if (value is ObjectId id)
            {
                Remove(id);
            }
        }

        void ICollection.CopyTo(Array array, int index) => ((ICollection)_ids).CopyTo(array, index);
    }

    /// <summary>A list of objects, as AutoCAD's <c>DBObjectCollection</c>: what <see cref="Entity.Explode"/> fills.</summary>
    public sealed class DBObjectCollection : DisposableWrapper, IList
    {
        private readonly List<DBObject> _objects = new List<DBObject>();

        /// <summary>Makes an empty list.</summary>
        public DBObjectCollection() { }

        /// <summary>Gets how many objects there are.</summary>
        public int Count => _objects.Count;

        bool IList.IsReadOnly => false;

        bool IList.IsFixedSize => false;

        bool ICollection.IsSynchronized => false;

        object ICollection.SyncRoot => this;

        /// <summary>Gets or sets the object at a place.</summary>
        /// <param name="index">The place, from 0.</param>
        /// <returns>The object.</returns>
        public DBObject this[int index]
        {
            get => _objects[index];
            set => _objects[index] = value;
        }

        object IList.this[int index]
        {
            get => this[index];
            set => this[index] = (DBObject)value;
        }

        /// <summary>Adds an object at the end.</summary>
        /// <param name="value">The object.</param>
        /// <returns>How many there are then: 1 for the first, as AutoCAD 2021 answers.</returns>
        public int Add(DBObject value)
        {
            _objects.Add(value);
            return _objects.Count;
        }

        /// <summary>Takes every object out; none is disposed.</summary>
        public void Clear() => _objects.Clear();

        /// <summary>Gets whether the list has an object.</summary>
        /// <param name="value">The object.</param>
        /// <returns>True where it has.</returns>
        public bool Contains(DBObject value) => IndexOf(value) >= 0;

        /// <summary>Copies the objects into an array.</summary>
        /// <param name="array">The array.</param>
        /// <param name="index">Where the first object goes.</param>
        public void CopyTo(DBObject[] array, int index) => _objects.CopyTo(array, index);

        /// <summary>Walks the objects.</summary>
        /// <returns>The walker.</returns>
        public IEnumerator GetEnumerator() => _objects.GetEnumerator();

        /// <summary>Gets the place of an object; -1 where the list has it not.</summary>
        /// <param name="value">The object.</param>
        /// <returns>The place.</returns>
        public int IndexOf(DBObject value) => _objects.FindIndex(o => ReferenceEquals(o, value));

        /// <summary>Puts an object at a place, those from there on moved up.</summary>
        /// <param name="index">The place.</param>
        /// <param name="value">The object.</param>
        public void Insert(int index, DBObject value) => _objects.Insert(index, value);

        /// <summary>Takes out the first of an object.</summary>
        /// <param name="value">The object.</param>
        public void Remove(DBObject value) => _objects.Remove(value);

        /// <summary>Takes out the object at a place.</summary>
        /// <param name="index">The place.</param>
        public void RemoveAt(int index) => _objects.RemoveAt(index);

        // As AutoCAD 2021, the count and not the place, here too.
        int IList.Add(object value) => Add((DBObject)value);

        bool IList.Contains(object value) => value is DBObject o && Contains(o);

        int IList.IndexOf(object value) => value is DBObject o ? IndexOf(o) : -1;

        void IList.Insert(int index, object value) => Insert(index, (DBObject)value);

        void IList.Remove(object value)
        {
            if (value is DBObject o)
            {
                Remove(o);
            }
        }

        void ICollection.CopyTo(Array array, int index) => ((ICollection)_objects).CopyTo(array, index);
    }
}
