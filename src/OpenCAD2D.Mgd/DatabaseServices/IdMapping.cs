using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>An object and the copy made of it, as AutoCAD's <c>IdPair</c>.</summary>
    public struct IdPair
    {
        /// <summary>Makes a pair.</summary>
        /// <param name="key">The object copied.</param>
        /// <param name="value">The copy.</param>
        /// <param name="isCloned">Whether it was copied.</param>
        /// <param name="isPrimary">Whether it was asked for, and not brought along.</param>
        /// <param name="isOwnerTranslated">Whether what owns the copy is in the drawing it went to.</param>
        public IdPair(ObjectId key, ObjectId value, bool isCloned, bool isPrimary, bool isOwnerTranslated)
        {
            Key = key;
            Value = value;
            IsCloned = isCloned;
            IsPrimary = isPrimary;
            IsOwnerTranslated = isOwnerTranslated;
        }

        /// <summary>Gets the object copied.</summary>
        public ObjectId Key { get; }

        /// <summary>Gets the copy.</summary>
        public ObjectId Value { get; }

        /// <summary>Gets whether the object was copied.</summary>
        public bool IsCloned { get; }

        /// <summary>Gets whether it was asked for, and not brought along.</summary>
        public bool IsPrimary { get; }

        /// <summary>Gets whether what owns the copy is in the drawing it went to.</summary>
        public bool IsOwnerTranslated { get; }

        /// <summary>Whether two pairs are the same in all five.</summary>
        /// <param name="a">A pair.</param>
        /// <param name="b">Another.</param>
        /// <returns>True where they are.</returns>
        public static bool operator ==(IdPair a, IdPair b) =>
            a.Key == b.Key
            && a.Value == b.Value
            && a.IsCloned == b.IsCloned
            && a.IsPrimary == b.IsPrimary
            && a.IsOwnerTranslated == b.IsOwnerTranslated;

        /// <summary>Whether two pairs differ.</summary>
        /// <param name="a">A pair.</param>
        /// <param name="b">Another.</param>
        /// <returns>True where they differ.</returns>
        public static bool operator !=(IdPair a, IdPair b) => !(a == b);

        /// <summary>Whether an object is an equal pair.</summary>
        /// <param name="obj">The object.</param>
        /// <returns>True where it is.</returns>
        public override bool Equals(object obj) => obj is IdPair other && this == other;

        /// <summary>The hash of the two ids.</summary>
        /// <returns>The hash.</returns>
        public override int GetHashCode() => HashCode.Combine(Key, Value);

        /// <summary>The pair as <c>((337),(341))</c>.</summary>
        /// <returns>The words.</returns>
        public override string ToString() => ToString(CultureInfo.CurrentCulture);

        /// <summary>The pair as <c>((337),(341))</c>.</summary>
        /// <param name="provider">How numbers are written.</param>
        /// <returns>The words.</returns>
        public string ToString(IFormatProvider provider) => "(" + Key + "," + Value + ")";
    }

    /// <summary>Which objects were copied to which, as AutoCAD's <c>IdMapping</c>, walked as its pairs.</summary>
    public sealed class IdMapping : RXObject, IEnumerable
    {
        // The pairs in the order they were added, and where each key stands.
        private readonly List<IdPair> _pairs = new List<IdPair>();
        private readonly Dictionary<ObjectId, int> _at = new Dictionary<ObjectId, int>();

        /// <summary>Makes a mapping with nothing in it.</summary>
        public IdMapping()
            : base(true) { }

        /// <summary>Gets what the copy was made for.</summary>
        public DeepCloneType DeepCloneContext { get; internal set; } = DeepCloneType.Copy;

        /// <summary>Gets what was done where a name was taken already.</summary>
        public DuplicateRecordCloning DuplicateRecordCloning { get; internal set; }

        /// <summary>Gets or sets the drawing the copies are in.</summary>
        public Database DestinationDatabase { get; set; }

        /// <summary>Gets the drawing the objects were copied from.</summary>
        public Database OriginalDatabase { get; internal set; }

        /// <summary>Gets or sets the pair of an object.</summary>
        /// <param name="key">The object copied.</param>
        /// <returns>The pair.</returns>
        public IdPair this[ObjectId key]
        {
            get => Lookup(key);
            set => Change(value);
        }

        /// <summary>Adds a pair; one for the same object takes its place.</summary>
        /// <param name="pairToAdd">The pair.</param>
        public void Add(IdPair pairToAdd)
        {
            if (_at.TryGetValue(pairToAdd.Key, out int at))
            {
                _pairs[at] = pairToAdd;
                return;
            }

            _at.Add(pairToAdd.Key, _pairs.Count);
            _pairs.Add(pairToAdd);
        }

        /// <summary>Puts a pair in the place of that of the same object; eKeyNotFound where there is none.</summary>
        /// <param name="pairToChange">The pair.</param>
        public void Change(IdPair pairToChange) => _pairs[At(pairToChange.Key)] = pairToChange;

        /// <summary>Gets whether an object has a pair.</summary>
        /// <param name="key">The object copied.</param>
        /// <returns>True where it has.</returns>
        public bool Contains(ObjectId key) => _at.ContainsKey(key);

        /// <summary>Takes out the pair of an object; eKeyNotFound where there is none.</summary>
        /// <param name="key">The object copied.</param>
        public void Delete(ObjectId key)
        {
            int at = At(key);
            _pairs.RemoveAt(at);
            _at.Remove(key);

            for (int i = at; i < _pairs.Count; i++)
            {
                _at[_pairs[i].Key] = i;
            }
        }

        /// <summary>Gets the pair of an object.</summary>
        /// <param name="key">The object copied.</param>
        /// <returns>The pair.</returns>
        /// <exception cref="InvalidOperationException">Thrown where the object has none.</exception>
        public IdPair Lookup(ObjectId key) =>
            _at.TryGetValue(key, out int at)
                ? _pairs[at]
                : throw new InvalidOperationException("The object has no pair.");

        /// <summary>Walks the pairs, in the order they were added.</summary>
        /// <returns>The walker.</returns>
        public IEnumerator GetEnumerator() => _pairs.GetEnumerator();

        private int At(ObjectId key) =>
            _at.TryGetValue(key, out int at) ? at : throw new Exception(ErrorStatus.KeyNotFound);
    }
}
