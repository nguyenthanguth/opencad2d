using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

namespace OpenCAD2D.Runtime
{
    /// <summary>
    /// A dictionary of objects by name, as AutoCAD's <c>Runtime.Dictionary</c>: the class dictionary
    /// (<see cref="SystemObjects.ClassDictionary"/>). Names are found whatever their case, walked in order, and given an id
    /// from 1. It is read only here.
    /// </summary>
    public class Dictionary : RXObject, IDictionary
    {
        private readonly string[] _keys;
        private readonly Dictionary<string, RXObject> _items;

        internal Dictionary(IEnumerable<KeyValuePair<string, RXObject>> items)
        {
            _items = new Dictionary<string, RXObject>(StringComparer.OrdinalIgnoreCase);

            foreach (KeyValuePair<string, RXObject> item in items)
            {
                _items.Add(item.Key, item.Value);
            }

            _keys = _items
                .Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase)
                .ThenBy(k => k, StringComparer.Ordinal)
                .ToArray();
        }

        /// <summary>Gets how many objects the dictionary has.</summary>
        public virtual int Count => _keys.Length;

        /// <summary>Gets true, as AutoCAD 2021 answers, though names are found whatever their case.</summary>
        public virtual bool IsCaseSensitive => true;

        /// <summary>Gets true: the names are walked in order.</summary>
        public virtual bool IsSorted => true;

        /// <summary>Gets true: the objects are the dictionary's own.</summary>
        public virtual bool DeletesObjects => true;

        /// <summary>Gets the object of a name; null for no such.</summary>
        /// <param name="key">The name.</param>
        public virtual RXObject this[string key]
        {
            get => At(key);
        }

        /// <summary>Gives the object of a name; null for no such.</summary>
        /// <param name="key">The name.</param>
        /// <returns>The object.</returns>
        public virtual RXObject At(string key) => _items.TryGetValue(key, out RXObject found) ? found : null;

        /// <summary>Gives the object of an id; null for no such.</summary>
        /// <param name="id">The id.</param>
        /// <returns>The object.</returns>
        public virtual RXObject At(int id) => Contains(id) ? _items[_keys[id - 1]] : null;

        /// <summary>Gets whether there is an object of the name.</summary>
        /// <param name="key">The name.</param>
        /// <returns>True when there is.</returns>
        public virtual bool Contains(string key) => _items.ContainsKey(key);

        /// <summary>Gets whether there is an object of the id.</summary>
        /// <param name="id">The id.</param>
        /// <returns>True when there is.</returns>
        public virtual bool Contains(int id) => id >= 1 && id <= _keys.Length;

        /// <summary>Gives the id of a name; 0 for no such.</summary>
        /// <param name="key">The name.</param>
        /// <returns>The id.</returns>
        public virtual int IdAt(string key) =>
            _items.ContainsKey(key)
                ? Array.FindIndex(_keys, k => k.Equals(key, StringComparison.OrdinalIgnoreCase)) + 1
                : 0;

        /// <summary>Gives the name of an id, as the dictionary writes it; empty for no such.</summary>
        /// <param name="id">The id.</param>
        /// <returns>The name.</returns>
        public virtual string KeyAt(int id) => Contains(id) ? _keys[id - 1] : string.Empty;

        /// <summary>Copies the names and objects into an array.</summary>
        /// <param name="array">The array.</param>
        /// <param name="index">Where in the array the first goes.</param>
        public void CopyTo(DictionaryEntry[] array, int index) => ((ICollection)this).CopyTo(array, index);

        /// <summary>Walks the names and objects, in the order of the names.</summary>
        /// <returns>The walker.</returns>
        public virtual IDictionaryEnumerator GetEnumerator()
        {
            var entries = new System.Collections.Specialized.ListDictionary(StringComparer.Ordinal);

            foreach (string key in _keys)
            {
                entries.Add(key, _items[key]);
            }

            return entries.GetEnumerator();
        }

        object IDictionary.this[object key]
        {
            get => At((string)key);
            set => throw new NotSupportedException("The dictionary is read only.");
        }

        ICollection IDictionary.Keys => _keys.ToArray();

        ICollection IDictionary.Values => _keys.Select(k => _items[k]).ToArray();

        bool IDictionary.IsReadOnly => false;

        bool IDictionary.IsFixedSize => false;

        bool ICollection.IsSynchronized => false;

        object ICollection.SyncRoot => this;

        bool IDictionary.Contains(object key) => key is string name && Contains(name);

        void IDictionary.Add(object key, object value) =>
            throw new NotSupportedException("The dictionary is read only.");

        void IDictionary.Clear() => throw new NotSupportedException("The dictionary is read only.");

        void IDictionary.Remove(object key) => throw new NotSupportedException("The dictionary is read only.");

        void ICollection.CopyTo(Array array, int index)
        {
            foreach (string key in _keys)
            {
                array.SetValue(new DictionaryEntry(key, _items[key]), index++);
            }
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
