using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace OpenCAD2D.MgdNames
{
    /// <summary>
    /// Writes the lists of AutoCAD's Geometry that are alike but for what they hold, from Tables/Collections.tsv: a class and
    /// its walker for each line.
    /// </summary>
    internal static class Collections
    {
        // {N} is the class, {T} the element and {W} what one element is called.
        private const string Template = """
                /// <summary>A list of {W}s, as AutoCAD's <c>{N}</c>.</summary>
                /// <remarks>A {W} is found with <c>==</c>. A <c>foreach</c> sees what is added while it runs.</remarks>
                public class {N} : IList
                {
                    /// <summary>The room an empty list starts with: 10.</summary>
                    public const int DefaultSize = 10;

                    private {T}[] _items;
                    private int _count;

                    /// <summary>Makes an empty list with room for <see cref="DefaultSize"/>.</summary>
                    public {N}()
                        : this(DefaultSize) { }

                    /// <summary>Makes an empty list with room for so many.</summary>
                    /// <param name="capacity">The room.</param>
                    public {N}(int capacity) => _items = new {T}[capacity];

                    /// <summary>Makes a list of what an array holds, with room for no more.</summary>
                    /// <param name="values">What to copy.</param>
                    public {N}({T}[] values)
                    {
                        _items = new {T}[values.Length];
                        Array.Copy(values, _items, values.Length);
                        _count = values.Length;
                    }

                    /// <summary>Gets how many there are.</summary>
                    public virtual int Count => _count;

                    /// <summary>
                    /// Gets or sets how many there is room for. A room of just Count is not taken, as in AutoCAD 2021: TrimToSize gives that.
                    /// </summary>
                    /// <exception cref="ArgumentOutOfRangeException">Set below <see cref="Count"/>.</exception>
                    public virtual int Capacity
                    {
                        get => _items.Length;
                        set
                        {
                            if (value < _count)
                            {
                                throw new ArgumentOutOfRangeException(nameof(value));
                            }

                            if (value > _count)
                            {
                                Array.Resize(ref _items, value);
                            }
                        }
                    }

                    /// <summary>Gets false: the list grows.</summary>
                    public virtual bool IsFixedSize => false;

                    /// <summary>Gets false: the list can be written.</summary>
                    public virtual bool IsReadOnly => false;

                    /// <summary>Gets false: the list is not for two threads at once.</summary>
                    public virtual bool IsSynchronized => false;

                    /// <summary>Gets the list itself.</summary>
                    public virtual object SyncRoot => this;

                    /// <summary>Gets or sets one by its place.</summary>
                    /// <param name="index">The place, from 0.</param>
                    /// <exception cref="ArgumentOutOfRangeException">Outside the list.</exception>
                    public virtual {T} this[int index]
                    {
                        get => _items[Inside(index)];
                        set => _items[Inside(index)] = value;
                    }

                    object IList.this[int index]
                    {
                        get => this[index];
                        set => this[index] = Given(value);
                    }

                    /// <summary>Puts one at the end.</summary>
                    /// <param name="value">The {W}.</param>
                    /// <returns>Its place.</returns>
                    public virtual int Add({T} value)
                    {
                        Room(1);
                        _items[_count] = value;
                        return _count++;
                    }

                    /// <summary>Puts several at the end.</summary>
                    /// <param name="range">What to add.</param>
                    public virtual void AddRange({T}[] range)
                    {
                        ArgumentNullException.ThrowIfNull(range);
                        Room(range.Length);
                        Array.Copy(range, 0, _items, _count, range.Length);
                        _count += range.Length;
                    }

                    /// <summary>Puts one at a place, moving those from there on.</summary>
                    /// <param name="index">The place, 0 to one before <see cref="Count"/>.</param>
                    /// <exception cref="ArgumentOutOfRangeException">
                    /// Anywhere else, at <see cref="Count"/> too: AutoCAD 2021 adds nothing at the end this way.
                    /// </exception>
                    /// <param name="value">The {W}.</param>
                    public virtual void Insert(int index, {T} value)
                    {
                        Inside(index);
                        Room(1);
                        Array.Copy(_items, index, _items, index + 1, _count - index);
                        _items[index] = value;
                        _count++;
                    }

                    /// <summary>Takes out the first that is equal.</summary>
                    /// <param name="value">The {W}.</param>
                    /// <exception cref="ArgumentOutOfRangeException">Where there is none.</exception>
                    public virtual void Remove({T} value) => RemoveAt(IndexOf(value));

                    /// <summary>Takes out the one at a place.</summary>
                    /// <param name="index">The place.</param>
                    public virtual void RemoveAt(int index)
                    {
                        Inside(index);
                        _count--;
                        Array.Copy(_items, index + 1, _items, index, _count - index);
                    }

                    /// <summary>Takes out all, keeping the room.</summary>
                    public virtual void Clear() => _count = 0;

                    /// <summary>Whether one that is equal is in the list.</summary>
                    /// <param name="value">The {W}.</param>
                    /// <returns>True where it is.</returns>
                    public virtual bool Contains({T} value) => IndexOf(value) >= 0;

                    /// <summary>The place of the first that is equal.</summary>
                    /// <param name="value">The {W}.</param>
                    /// <returns>The place; -1 where there is none.</returns>
                    public virtual int IndexOf({T} value)
                    {
                        for (int i = 0; i < _count; i++)
                        {
                            if (_items[i] == value)
                            {
                                return i;
                            }
                        }

                        return -1;
                    }

                    /// <summary>Writes the list into an array.</summary>
                    /// <param name="array">Where to.</param>
                    /// <param name="index">The place of the first.</param>
                    public virtual void CopyTo({T}[] array, int index) => Array.Copy(_items, 0, array, index, _count);

                    void ICollection.CopyTo(Array array, int index) => Array.Copy(_items, 0, array, index, _count);

                    /// <summary>The list in an array of its own.</summary>
                    /// <returns>The array.</returns>
                    public virtual {T}[] ToArray()
                    {
                        var copy = new {T}[_count];
                        Array.Copy(_items, copy, _count);
                        return copy;
                    }

                    /// <summary>Gives back the room nothing is in.</summary>
                    public virtual void TrimToSize() => Array.Resize(ref _items, _count);

                    /// <summary>Walks through the list.</summary>
                    /// <returns>The walker.</returns>
                    public virtual {N}Enumerator GetEnumerator() => new(this);

                    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

                    int IList.Add(object value) => Add(Given(value));

                    bool IList.Contains(object value) => Contains(Given(value));

                    int IList.IndexOf(object value) => IndexOf(Given(value));

                    void IList.Insert(int index, object value) => Insert(index, Given(value));

                    void IList.Remove(object value) => Remove(Given(value));

                    // AutoCAD 2021 throws NullReferenceException for what is not of the kind.
                    private static {T} Given(object value) =>
                        value is {T} given ? given : throw new NullReferenceException();

                    private int Inside(int index) =>
                        index >= 0 && index < _count ? index : throw new ArgumentOutOfRangeException(nameof(index));

                    // Twice the room, or as much as is needed where that is more.
                    private void Room(int more)
                    {
                        if (_count + more > _items.Length)
                        {
                            Array.Resize(ref _items, Math.Max(_items.Length * 2, _count + more));
                        }
                    }
                }

                /// <summary>Walks through a <see cref="{N}"/>, as AutoCAD's <c>{N}Enumerator</c>.</summary>
                public sealed class {N}Enumerator : IEnumerator
                {
                    private readonly {N} _list;
                    private int _at = -1;

                    /// <summary>Starts before the first of a list.</summary>
                    /// <param name="col">The list.</param>
                    public {N}Enumerator({N} col) => _list = col;

                    /// <summary>Gets the one the walker is at.</summary>
                    /// <exception cref="ArgumentOutOfRangeException">Before the first or past the last.</exception>
                    public {T} Current => _list[_at];

                    object IEnumerator.Current => Current;

                    /// <summary>Goes on to the next.</summary>
                    /// <returns>False past the last.</returns>
                    public bool MoveNext() => ++_at < _list.Count;

                    /// <summary>Goes back to before the first.</summary>
                    public void Reset() => _at = -1;
                }

            """;

        // The class and walker of each line of the table, in the table's order.
        internal static string File(string table)
        {
            var blocks = new List<string>();
            var names = new HashSet<string>(StringComparer.Ordinal);

            foreach ((string[] cells, string place) in Tables.Rows(table))
            {
                if (cells.Length != 3 || !cells.All(Tables.IsName) || !names.Add(cells[0]))
                {
                    throw new InvalidDataException(place + ": a list's name, its element and the word for one, once.");
                }

                blocks.Add(
                    Template
                        .Replace("\r", string.Empty)
                        .Replace("{N}", cells[0])
                        .Replace("{T}", cells[1])
                        .Replace("{W}", cells[2])
                );
            }

            var text = new StringBuilder(Generator.Head());
            text.Append("using System;\nusing System.Collections;\n\nnamespace OpenCAD2D.Geometry\n{\n");
            text.Append(string.Join("\n", blocks)).Append("}\n");
            return text.ToString();
        }
    }
}
