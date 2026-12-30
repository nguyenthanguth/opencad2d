using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>A name of a dictionary and its object, as AutoCAD's <c>DBDictionaryEntry</c>.</summary>
    public struct DBDictionaryEntry
    {
        /// <summary>Makes an entry.</summary>
        /// <param name="key">The name.</param>
        /// <param name="value">The object.</param>
        public DBDictionaryEntry(string key, ObjectId value)
        {
            Key = key;
            Value = value;
        }

        /// <summary>Gets or sets the name.</summary>
        public string Key { get; set; }

        /// <summary>Gets or sets the object.</summary>
        public ObjectId Value { get; set; }

        /// <summary>Gives the entry as .NET's.</summary>
        /// <param name="entry">The entry.</param>
        public static explicit operator DictionaryEntry(DBDictionaryEntry entry) =>
            new DictionaryEntry(entry.Key, entry.Value);

        /// <summary>Gives .NET's entry as this one.</summary>
        /// <param name="entry">The entry.</param>
        public static explicit operator DBDictionaryEntry(DictionaryEntry entry) =>
            new DBDictionaryEntry((string)entry.Key, (ObjectId)entry.Value);

        /// <summary>The entry as <c>(name,(id))</c>.</summary>
        /// <returns>The words.</returns>
        public override string ToString() => ToString(CultureInfo.CurrentCulture);

        /// <summary>The entry as <c>(name,(id))</c>.</summary>
        /// <param name="provider">The culture.</param>
        /// <returns>The words.</returns>
        public string ToString(IFormatProvider provider) => "(" + Key + "," + Value + ")";
    }

    /// <summary>Walks a dictionary, as AutoCAD's <c>DbDictionaryEnumerator</c>.</summary>
    public class DbDictionaryEnumerator : RXObject, IDictionaryEnumerator
    {
        private readonly DBDictionaryEntry[] _entries;
        private int _at = -1;

        internal DbDictionaryEnumerator(DBDictionaryEntry[] entries)
            : base(true) => _entries = entries;

        /// <summary>Gets the entry walked to.</summary>
        public DBDictionaryEntry Current => _entries[_at];

        /// <summary>Gets <see cref="Current"/>.</summary>
        public DBDictionaryEntry Entry => Current;

        /// <summary>Gets the name walked to.</summary>
        public string Key => Current.Key;

        /// <summary>Gets the object walked to.</summary>
        public ObjectId Value => Current.Value;

        DictionaryEntry IDictionaryEnumerator.Entry => (DictionaryEntry)Current;

        object IDictionaryEnumerator.Key => Key;

        object IDictionaryEnumerator.Value => Value;

        object IEnumerator.Current => (DictionaryEntry)Current;

        /// <summary>Walks to the next.</summary>
        /// <returns>False past the last.</returns>
        public virtual bool MoveNext() => ++_at < _entries.Length;

        /// <summary>Goes back before the first.</summary>
        public virtual void Reset() => _at = -1;
    }

    /// <summary>
    /// Objects kept under names, as AutoCAD's <c>DBDictionary</c>: where tools keep their data. Names are taken without
    /// regard to case and walked in their order; a name has none of <c>&lt; &gt; / \ " : ; ? * | , = `</c>, and one that
    /// begins with * is given a number, *A as *A1.
    /// </summary>
    public class DBDictionary : DBObject, IDictionary
    {
        private static readonly char[] Refused = { '<', '>', '/', '\\', '"', ':', ';', '?', '*', '|', ',', '=', '`' };

        /// <summary>Makes an empty dictionary, in no drawing: <see cref="SetAt"/> puts it in one.</summary>
        public DBDictionary()
            : base(new DxfDBDictionary()) { }

        internal DBDictionary(Database database, ulong handle)
            : base(database, handle) { }

        private DxfDBDictionary Entries => (DxfDBDictionary)Dxf;

        /// <summary>Gets how many entries there are.</summary>
        public virtual int Count => Entries.Count;

        /// <summary>Gets or sets whether the dictionary owns its entries hard, so that PURGE keeps them.</summary>
        public bool TreatElementsAsHard
        {
            get => Entries.TreatElementsAsHard;
            set => Change<DxfDBDictionary>(d => d.TreatElementsAsHard = value);
        }

        /// <summary>Gets the dictionary with its erased entries: an erased object leaves no entry here.</summary>
        public DBDictionary IncludingErased => this;

        /// <summary>Gets what WBLOCK and INSERT do where a name is taken: ignore.</summary>
        public override DuplicateRecordCloning MergeStyle
        {
            get => DuplicateRecordCloning.Ignore;
            set => throw new Exception(ErrorStatus.NotImplementedYet, "A dictionary keeps its merge style.");
        }

        /// <summary>Gets the id of a name's object, or puts a new object under a name.</summary>
        /// <param name="key">The name.</param>
        /// <returns>The id, as an object.</returns>
        public object this[string key]
        {
            get => GetAt(key);
            set => SetAt(key, (DBObject)value);
        }

        /// <summary>Gets the id of the object of a name; eKeyNotFound where there is none.</summary>
        /// <param name="entryName">The name.</param>
        /// <returns>The id.</returns>
        public virtual ObjectId GetAt(string entryName) =>
            Contains(entryName) ? IdOfValue(Entries.GetAt(entryName)) : throw new Exception(ErrorStatus.KeyNotFound);

        /// <summary>Gets whether the dictionary has a name.</summary>
        /// <param name="entryName">The name.</param>
        /// <returns>True where it has.</returns>
        public bool Contains(string entryName) => !string.IsNullOrWhiteSpace(entryName) && Entries.Contains(entryName);

        /// <summary>Gets whether the dictionary names an object.</summary>
        /// <param name="objId">The object.</param>
        /// <returns>True where it does.</returns>
        public bool Contains(ObjectId objId) => NameOf(objId) != null;

        /// <summary>Gets the name of an object; eKeyNotFound where no entry names it.</summary>
        /// <param name="objId">The object.</param>
        /// <returns>The name.</returns>
        public virtual string NameAt(ObjectId objId) => NameOf(objId) ?? throw new Exception(ErrorStatus.KeyNotFound);

        /// <summary>
        /// Puts an object in no drawing under a name, the one that stood there erased; the transaction is then told of it.
        /// </summary>
        /// <param name="searchKey">The name.</param>
        /// <param name="newValue">The object: a dictionary or an xrecord.</param>
        /// <returns>The id of the object.</returns>
        public ObjectId SetAt(string searchKey, DBObject newValue)
        {
            ArgumentNullException.ThrowIfNull(newValue);
            string key = Checked(searchKey);
            RequireWrite();

            if (Home == null)
            {
                throw new Exception(ErrorStatus.NoDatabase);
            }

            if (newValue.Home != null)
            {
                throw new Exception(ErrorStatus.AlreadyInDB);
            }

            TellOpening();
            ReceivedChild = true;

            if (newValue is MlineStyle style)
            {
                Change<DxfDBDictionary>(entries =>
                {
                    if (entries.Contains(key))
                    {
                        Discard(entries, key);
                    }
                });
                DxfDBObject put = null;
                Change<DxfDBDictionary>(_ => put = style.PutInto(this, key));
                Home.Adopt(newValue, put);
                return newValue.ObjectId;
            }

            if (newValue is Filters.SpatialFilter clip)
            {
                Change<DxfDBDictionary>(entries =>
                {
                    if (entries.Contains(key))
                    {
                        Discard(entries, key);
                    }
                });
                Change<DxfDBDictionary>(entries => clip.PutInto(entries, key));
                Home.Adopt(clip, clip.Dxf);
                return clip.ObjectId;
            }

            DxfDBObject made = newValue.Dxf;

            if (made is DxfEntity)
            {
                throw new Exception(ErrorStatus.NotThatKindOfClass);
            }

            Change<DxfDBDictionary>(entries =>
            {
                if (entries.Contains(key))
                {
                    Discard(entries, key);
                }

                Refusals.Run(() => entries.SetAt(key, made));
            });
            Home.Adopt(newValue, made);
            return newValue.ObjectId;
        }

        /// <summary>Takes a name out; its object stays.</summary>
        /// <param name="key">The name.</param>
        /// <returns>The id of the object.</returns>
        public ObjectId Remove(string key)
        {
            ObjectId id = GetAt(key);
            Change<DxfDBDictionary>(d => d.Remove(key));
            return id;
        }

        /// <summary>Takes out the name of an object.</summary>
        /// <param name="objId">The object.</param>
        public void Remove(ObjectId objId) => Remove(NameAt(objId));

        /// <summary>Gives an entry another name.</summary>
        /// <param name="oldName">The name it has.</param>
        /// <param name="newName">The name it takes.</param>
        /// <exception cref="InvalidOperationException">Thrown where there is no such name, or the new one is taken.</exception>
        public void SetName(string oldName, string newName)
        {
            string key = Checked(newName);

            if (
                !Contains(oldName)
                || (Contains(key) && !string.Equals(oldName, key, StringComparison.OrdinalIgnoreCase))
            )
            {
                throw new InvalidOperationException("There is no such name, or the new one is taken.");
            }

            Change<DxfDBDictionary>(d => d.SetName(oldName, key));
        }

        /// <summary>Walks the entries in the order of their names.</summary>
        /// <returns>The walker.</returns>
        public DbDictionaryEnumerator GetEnumerator() =>
            new DbDictionaryEnumerator(
                Entries
                    .Where(e => e.Value != null)
                    .OrderBy(e => e.Key, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(e => e.Key, StringComparer.Ordinal)
                    .Select(e => new DBDictionaryEntry(e.Key, IdOfValue(e.Value)))
                    .ToArray()
            );

        /// <summary>Copies the entries into an array.</summary>
        /// <param name="array">The array.</param>
        /// <param name="index">Where the first goes.</param>
        public void CopyTo(DBDictionaryEntry[] array, int index)
        {
            ArgumentNullException.ThrowIfNull(array);

            for (DbDictionaryEnumerator walk = GetEnumerator(); walk.MoveNext(); )
            {
                array[index++] = walk.Current;
            }
        }

        private ObjectId IdOfValue(DxfDBObject value) =>
            Home == null || value == null ? ObjectId.Null : Home.IdOf(value);

        private string NameOf(ObjectId id) =>
            Home != null && ReferenceEquals(id.Database, Home)
                ? Entries.FirstOrDefault(e => e.Value != null && IdOfValue(e.Value) == id).Key
                : null;

        // The object a name stood for is erased, a dictionary with what it holds, as AutoCAD 2021 does; one of another kind
        // is taken out.
        private void Discard(DxfDBDictionary entries, string key)
        {
            DxfDBObject old = entries.GetAt(key);

            if (old is DxfXrecord)
            {
                Refusals.Run(old.Erase);
            }
            else if (!(old is DxfDBDictionary held) || !CadObjectRecords.EraseDictionary(Home.Drawing, held))
            {
                entries.Remove(key);
            }
        }

        private string Checked(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                throw new Exception(ErrorStatus.InvalidKey);
            }

            // AutoCAD 2021 gives an entry named * alone a name *A and a number.
            name = name == "*" ? "*A" : name;
            bool anonymous = name[0] == '*' && name.Length > 1;

            if (name.IndexOfAny(Refused, anonymous ? 1 : 0) >= 0)
            {
                throw new Exception(ErrorStatus.InvalidKey);
            }

            if (!anonymous)
            {
                return name;
            }

            int number = 1;

            while (Entries.Contains(name + number.ToString(CultureInfo.InvariantCulture)))
            {
                number++;
            }

            return name + number.ToString(CultureInfo.InvariantCulture);
        }

        bool IDictionary.IsFixedSize => false;

        bool IDictionary.IsReadOnly => false;

        bool ICollection.IsSynchronized => false;

        object ICollection.SyncRoot => this;

        ICollection IDictionary.Keys => Walked().Select(e => e.Key).ToArray();

        ICollection IDictionary.Values => Walked().Select(e => e.Value).ToArray();

        object IDictionary.this[object key]
        {
            get => this[(string)key];
            set => this[(string)key] = value;
        }

        void IDictionary.Add(object key, object value) => SetAt((string)key, (DBObject)value);

        void IDictionary.Clear()
        {
            foreach (DBDictionaryEntry entry in Walked())
            {
                Remove(entry.Key);
            }
        }

        bool IDictionary.Contains(object key) => key is string name && Contains(name);

        void IDictionary.Remove(object key) => Remove((string)key);

        IDictionaryEnumerator IDictionary.GetEnumerator() => GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        void ICollection.CopyTo(Array array, int index)
        {
            foreach (DBDictionaryEntry entry in Walked())
            {
                array.SetValue(entry, index++);
            }
        }

        private List<DBDictionaryEntry> Walked()
        {
            var entries = new List<DBDictionaryEntry>();

            for (DbDictionaryEnumerator walk = GetEnumerator(); walk.MoveNext(); )
            {
                entries.Add(walk.Current);
            }

            return entries;
        }
    }

    /// <summary>
    /// A dictionary that gives one object for a name it has not, as AutoCAD's <c>DictionaryWithDefaultDictionary</c>. The
    /// dictionaries of a drawing that are of this kind are read; a new one is made as a <see cref="DBDictionary"/> only.
    /// </summary>
    public class DictionaryWithDefaultDictionary : DBDictionary
    {
        internal DictionaryWithDefaultDictionary(Database database, ulong handle)
            : base(database, handle) { }

        /// <summary>Gets the object given for a name the dictionary has not; null for none.</summary>
        public ObjectId DefaultId
        {
            get => Home.IdOfHandle(CadObjectRecords.DefaultOf((DxfDBDictionary)Dxf));
            set =>
                throw new Exception(ErrorStatus.NotImplementedYet, "The default of a dictionary is not changed yet.");
        }

        /// <summary>Gets the object of a name, or the default where the dictionary has not the name.</summary>
        /// <param name="entryName">The name.</param>
        /// <returns>The id.</returns>
        public override ObjectId GetAt(string entryName) =>
            !Contains(entryName) && DefaultId is { IsNull: false } standing ? standing : base.GetAt(entryName);
    }

    /// <summary>Walks the data of an xrecord, as AutoCAD's <c>XrecordEnumerator</c>, and changes it where it walks.</summary>
    public sealed class XrecordEnumerator : RXObject, IEnumerator<TypedValue>
    {
        private readonly Xrecord _record;
        private int _at = -1;

        internal XrecordEnumerator(Xrecord record)
            : base(true) => _record = record;

        /// <summary>Gets or sets the value walked to.</summary>
        public TypedValue Current
        {
            get => _record.Values[_at];
            set
            {
                List<TypedValue> values = _record.Values;
                values[_at] = value;
                _record.Values = values;
            }
        }

        /// <summary>Gets the code of the value walked to.</summary>
        public short CurrentTypeCode => Current.TypeCode;

        /// <summary>Gets <see cref="Current"/>.</summary>
        public object IEnumeratorCurrent => Current;

        object IEnumerator.Current => Current;

        /// <summary>Walks to the next.</summary>
        /// <returns>False past the last.</returns>
        public bool MoveNext() => ++_at < _record.Values.Count;

        /// <summary>Goes back before the first.</summary>
        public void Reset() => _at = -1;

        /// <summary>Puts values before the one walked to.</summary>
        /// <param name="data">The values.</param>
        public void InsertAtCurrent(ResultBuffer data)
        {
            ArgumentNullException.ThrowIfNull(data);
            List<TypedValue> values = _record.Values;
            values.InsertRange(Math.Max(_at, 0), data.AsArray());
            _record.Values = values;
        }

        /// <summary>Takes out the value walked to; the walk goes on with the one after it.</summary>
        public void RemoveCurrent()
        {
            List<TypedValue> values = _record.Values;
            values.RemoveAt(_at--);
            _record.Values = values;
        }
    }

    /// <summary>A list of typed values kept in a dictionary, as AutoCAD's <c>Xrecord</c>.</summary>
    public class Xrecord : DBObject, IEnumerable<TypedValue>
    {
        /// <summary>Makes an empty record, in no drawing: <see cref="DBDictionary.SetAt"/> puts it in one.</summary>
        public Xrecord()
            : base(new DxfXrecord()) { }

        internal Xrecord(Database database, ulong handle)
            : base(database, handle) { }

        private DxfXrecord Record => (DxfXrecord)Dxf;

        /// <summary>Gets or sets the values; null where there are none.</summary>
        public ResultBuffer Data
        {
            get => Groups.Read(Record.Data, Home);
            set
            {
                List<DxfTypedValue> groups = Groups.Write(value ?? throw new NullReferenceException(), Home);
                Change<DxfXrecord>(record => record.Data = groups);
            }
        }

        /// <summary>Gets or sets whether the ids of the data are copied with the objects they name: true.</summary>
        public bool XlateReferences
        {
            get => true;
            set
            {
                if (!value)
                {
                    throw new Exception(ErrorStatus.NotImplementedYet, "The ids of a record are always translated.");
                }
            }
        }

        /// <summary>Gets what WBLOCK and INSERT do where a name is taken: ignore.</summary>
        public override DuplicateRecordCloning MergeStyle
        {
            get => DuplicateRecordCloning.Ignore;
            set => throw new Exception(ErrorStatus.NotImplementedYet, "A record keeps its merge style.");
        }

        /// <summary>Adds values at the end.</summary>
        /// <param name="data">The values.</param>
        public void Append(ResultBuffer data)
        {
            List<DxfTypedValue> groups = Groups.Write(data ?? throw new NullReferenceException(), Home);
            Change<DxfXrecord>(record => record.Append(groups));
        }

        internal List<TypedValue> Values
        {
            get => new List<TypedValue>(Data?.AsArray() ?? Array.Empty<TypedValue>());
            set
            {
                List<DxfTypedValue> groups = Groups.Write(new ResultBuffer(value.ToArray()), Home);
                Change<DxfXrecord>(record => record.Data = groups);
            }
        }

        /// <summary>Walks the values.</summary>
        /// <returns>The walker.</returns>
        public XrecordEnumerator GetEnumerator() => new XrecordEnumerator(this);

        /// <summary>Walks the values.</summary>
        /// <returns>The walker.</returns>
        public virtual IEnumerator IEnumerableGetEnumerator() => GetEnumerator();

        /// <summary>Walks the values.</summary>
        /// <returns>The walker.</returns>
        public virtual IEnumerator<TypedValue> IEnumerableTypedValueGetEnumerator() => GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        IEnumerator<TypedValue> IEnumerable<TypedValue>.GetEnumerator() => GetEnumerator();
    }
}
