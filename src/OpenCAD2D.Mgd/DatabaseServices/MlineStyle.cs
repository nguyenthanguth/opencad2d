using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.Colors;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>
    /// One line of a multiline style, as AutoCAD's <c>MlineStyleElement</c>: how far it stands from the path, its colour and its
    /// linetype.
    /// </summary>
    public struct MlineStyleElement
    {
        /// <summary>Makes an element.</summary>
        /// <param name="offset">The distance from the path, above it on a segment going east.</param>
        /// <param name="color">The colour: by layer, by block or an index.</param>
        /// <param name="linetypeId">The linetype's record.</param>
        public MlineStyleElement(double offset, Color color, ObjectId linetypeId)
        {
            Offset = offset;
            Color = color;
            LinetypeId = linetypeId;
        }

        /// <summary>Gets the distance from the path.</summary>
        public double Offset { get; }

        /// <summary>Gets the colour.</summary>
        public Color Color { get; }

        /// <summary>Gets the linetype's record.</summary>
        public ObjectId LinetypeId { get; }

        /// <summary>Gets the element as text, such as <c>(2,yellow,(1A))</c>.</summary>
        /// <returns>The text.</returns>
        public override string ToString() => ToString(CultureInfo.CurrentCulture);

        /// <summary>Gets the element as text, its offset written by a format.</summary>
        /// <param name="provider">The format of the number.</param>
        /// <returns>The text.</returns>
        public string ToString(IFormatProvider provider) =>
            "(" + Offset.ToString(provider) + "," + Color + "," + LinetypeId + ")";
    }

    /// <summary>
    /// The elements of a multiline style, as AutoCAD's <c>MlineStyleElementCollection</c>: kept from the greatest offset to the
    /// least, an element added before the ones of its own offset.
    /// </summary>
    public sealed class MlineStyleElementCollection : ICollection
    {
        private readonly MlineStyle _style;

        internal MlineStyleElementCollection(MlineStyle style) => _style = style;

        /// <summary>Gets how many elements the style has.</summary>
        public int Count => _style.Read().Count;

        /// <summary>Gets or sets an element; setting one puts it where its offset belongs.</summary>
        /// <param name="index">The index, from 0.</param>
        /// <exception cref="Runtime.Exception">eInvalidInput for an index the style has not.</exception>
        public MlineStyleElement this[int index]
        {
            get
            {
                List<MlineStyleElement> elements = _style.Read();
                return elements[Checked(index, elements)];
            }
            set
            {
                List<MlineStyleElement> elements = _style.Read();
                elements.RemoveAt(Checked(index, elements));
                Put(elements, value);
                _style.Write(elements);
            }
        }

        /// <summary>Adds an element where its offset belongs.</summary>
        /// <param name="element">The element.</param>
        /// <param name="checkIfReferenced">Whether a style that is in a drawing is refused.</param>
        /// <returns>The index it has.</returns>
        /// <exception cref="Runtime.Exception">
        /// eObjectIsReferenced for a style in a drawing, checked, and for one multilines are drawn by.
        /// </exception>
        public int Add(MlineStyleElement element, bool checkIfReferenced)
        {
            // A multiline drawn by the style could not be read with another element more.
            if ((checkIfReferenced && _style.Database != null) || _style.IsDrawnBy)
            {
                throw new Exception(ErrorStatus.ObjectIsReferenced);
            }

            List<MlineStyleElement> elements = _style.Read();
            int at = Put(elements, element);
            _style.Write(elements);
            return at;
        }

        /// <summary>Takes an element out.</summary>
        /// <param name="index">The index.</param>
        /// <exception cref="Runtime.Exception">
        /// eInvalidInput for an index the style has not, and for the last element of a style in a drawing;
        /// eObjectIsReferenced for a style multilines are drawn by.
        /// </exception>
        public void RemoveAt(int index)
        {
            List<MlineStyleElement> elements = _style.Read();
            elements.RemoveAt(Checked(index, elements));

            if (_style.IsDrawnBy)
            {
                throw new Exception(ErrorStatus.ObjectIsReferenced);
            }

            _style.Write(elements);
        }

        /// <summary>Copies the elements into an array.</summary>
        /// <param name="array">The array.</param>
        /// <param name="index">Where in it they begin.</param>
        public void CopyTo(MlineStyleElement[] array, int index) => _style.Read().CopyTo(array, index);

        /// <summary>Gets an enumerator of the elements as they are now.</summary>
        /// <returns>The enumerator.</returns>
        public MlineStyleElementCollectionEnumerator GetEnumerator() => new(this);

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        void ICollection.CopyTo(Array array, int index) => ((ICollection)_style.Read()).CopyTo(array, index);

        bool ICollection.IsSynchronized => false;

        object ICollection.SyncRoot => this;

        internal List<MlineStyleElement> Read() => _style.Read();

        private static int Checked(int index, List<MlineStyleElement> elements) =>
            index >= 0 && index < elements.Count ? index : throw new Exception(ErrorStatus.InvalidInput);

        // Before the first element that does not stand farther out.
        private static int Put(List<MlineStyleElement> elements, MlineStyleElement element)
        {
            int at = elements.FindIndex(e => e.Offset <= element.Offset);
            at = at < 0 ? elements.Count : at;
            elements.Insert(at, element);
            return at;
        }
    }

    /// <summary>Walks the elements of a multiline style, as AutoCAD's <c>MlineStyleElementCollectionEnumerator</c>.</summary>
    public sealed class MlineStyleElementCollectionEnumerator : IEnumerator
    {
        private readonly List<MlineStyleElement> _elements;
        private int _at = -1;

        /// <summary>Makes an enumerator of a collection as it is now.</summary>
        /// <param name="col">The collection.</param>
        public MlineStyleElementCollectionEnumerator(MlineStyleElementCollection col)
        {
            ArgumentNullException.ThrowIfNull(col);
            _elements = col.Read();
        }

        /// <summary>Gets the element the enumerator stands on.</summary>
        public MlineStyleElement Current => _elements[_at];

        object IEnumerator.Current => Current;

        /// <summary>Steps to the next element.</summary>
        /// <returns>Whether there is one.</returns>
        public bool MoveNext() => ++_at < _elements.Count;

        /// <summary>Goes back before the first element.</summary>
        public void Reset() => _at = -1;
    }

    /// <summary>
    /// A style of multilines, as AutoCAD's <c>MlineStyle</c>, an entry of <see cref="Database.MLStyleDictionaryId"/>: the
    /// elements, the caps, the fill and the joints. A new one has no element and its ends are at 0; STANDARD has two elements
    /// 0.5 each side and ends at 90 degrees. Angles are in radians, between 10 and 170 degrees.
    /// </summary>
    /// <remarks>A style that is in a drawing has one element or more.</remarks>
    public class MlineStyle : DBObject
    {
        // A style in no drawing; one in a drawing is read from its record.
        private sealed class Draft
        {
            internal string Name = string.Empty;
            internal readonly DxfMlineStyleSettings Settings = new()
            {
                Description = string.Empty,
                StartAngle = 0.0,
                EndAngle = 0.0,
            };
            internal List<MlineStyleElement> Elements = new();
        }

        private Draft _draft;

        // A record that stands for every style in no drawing: its data is never read.
        private static readonly Lazy<DxfMlineStyle> Placeholder = new(() =>
            new DxfDatabase("AC1032").AddMlineStyle("PLACEHOLDER", new DxfMlineStyleSettings())
        );

        /// <summary>Makes a style of no element, in no drawing: <see cref="DBDictionary.SetAt"/> puts it in one.</summary>
        public MlineStyle()
            : base(Placeholder.Value) => _draft = new Draft();

        internal MlineStyle(Database database, ulong handle)
            : base(database, handle) { }

        private DxfMlineStyle Own => (DxfMlineStyle)Dxf;

        /// <summary>
        /// Gets or sets the name the style's record holds, in capitals; the key it has in the dictionary stays. Multilines
        /// drawn by it take the new name.
        /// </summary>
        /// <exception cref="Runtime.Exception">
        /// eInvalidInput for STANDARD in a drawing, or a name with a character names may not have; eDuplicateRecordName for
        /// another style's key, which AutoCAD 2021 takes both.
        /// </exception>
        public string Name
        {
            get => _draft is { } draft ? draft.Name : Own.Name;
            set
            {
                RequireWrite();
                string name = (value ?? throw new NullReferenceException()).ToUpperInvariant();

                if (_draft is { } draft)
                {
                    draft.Name = name;
                    return;
                }

                if (name.Length == 0)
                {
                    throw new Exception(ErrorStatus.InvalidInput);
                }

                if (string.Equals(name, Own.Name, StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }

                Rename(name);
            }
        }

        /// <summary>Gets or sets the words that describe the style.</summary>
        public string Description
        {
            get => Settings.Description;
            set => Set(s => s.Description = value ?? string.Empty);
        }

        /// <summary>Gets or sets the angle of the start cap, in radians.</summary>
        public double StartAngle
        {
            get => Settings.StartAngle;
            set
            {
                double angle = Angle(value);
                Set(s => s.StartAngle = angle);
            }
        }

        /// <summary>Gets or sets the angle of the end cap, in radians.</summary>
        public double EndAngle
        {
            get => Settings.EndAngle;
            set
            {
                double angle = Angle(value);
                Set(s => s.EndAngle = angle);
            }
        }

        /// <summary>Gets or sets whether the multiline is filled between its outer elements.</summary>
        public bool Filled
        {
            get => Settings.Filled;
            set => Set(s => s.Filled = value);
        }

        /// <summary>Gets or sets whether a line is drawn across each joint.</summary>
        public bool ShowMiters
        {
            get => Settings.ShowMiters;
            set => Set(s => s.ShowMiters = value);
        }

        /// <summary>Gets or sets whether a line closes the start.</summary>
        public bool StartSquareCap
        {
            get => Settings.StartSquareCap;
            set => Set(s => s.StartSquareCap = value);
        }

        /// <summary>Gets or sets whether an arc joins the outer elements at the start.</summary>
        public bool StartRoundCap
        {
            get => Settings.StartRoundCap;
            set => Set(s => s.StartRoundCap = value);
        }

        /// <summary>Gets or sets whether arcs join the inner elements at the start.</summary>
        public bool StartInnerArcs
        {
            get => Settings.StartInnerArcs;
            set => Set(s => s.StartInnerArcs = value);
        }

        /// <summary>Gets or sets whether a line closes the end.</summary>
        public bool EndSquareCap
        {
            get => Settings.EndSquareCap;
            set => Set(s => s.EndSquareCap = value);
        }

        /// <summary>Gets or sets whether an arc joins the outer elements at the end.</summary>
        public bool EndRoundCap
        {
            get => Settings.EndRoundCap;
            set => Set(s => s.EndRoundCap = value);
        }

        /// <summary>Gets or sets whether arcs join the inner elements at the end.</summary>
        public bool EndInnerArcs
        {
            get => Settings.EndInnerArcs;
            set => Set(s => s.EndInnerArcs = value);
        }

        /// <summary>Gets or sets the colour of the fill.</summary>
        public Color FillColor
        {
            get => Color.Of(Settings.FillColor);
            set
            {
                DxfColor color = (value ?? throw new NullReferenceException()).ToDxf();
                Set(s => s.FillColor = color);
            }
        }

        /// <summary>Gets the elements.</summary>
        public MlineStyleElementCollection Elements => new(this);

        /// <summary>
        /// Takes what another style holds: its name, description, caps, fill, joints and angles, and its elements added to
        /// this one's, which a style in a drawing does only when not checked, as AutoCAD 2021 does.
        /// </summary>
        /// <param name="source">The other style.</param>
        /// <param name="checkIfReferenced">Whether a style in a drawing keeps its elements.</param>
        public void Set(MlineStyle source, bool checkIfReferenced)
        {
            ArgumentNullException.ThrowIfNull(source);
            RequireWrite();
            DxfMlineStyleSettings from = source.Settings;
            string name = source.Name;
            var elements = new List<MlineStyleElement>(Read());

            // A multiline drawn by the style could not be read with other elements.
            if (Database == null || (!checkIfReferenced && !IsDrawnBy))
            {
                // Each after those of its offset already taken, the source's order kept.
                foreach (MlineStyleElement element in source.Read())
                {
                    int at = elements.FindIndex(e => e.Offset < element.Offset);
                    elements.Insert(at < 0 ? elements.Count : at, element);
                }
            }

            if (_draft is { } draft)
            {
                Copy(from, draft.Settings);
                draft.Name = name;
                draft.Elements = elements;
                return;
            }

            Apply(
                s =>
                {
                    Copy(from, s);
                },
                elements
            );

            // A name the library does not take, one another style has, stays as it was.
            if (name.Length > 0 && !string.Equals(name, Own.Name, StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    Rename(name);
                }
                catch (Exception refused)
                    when (refused.ErrorStatus == ErrorStatus.DuplicateRecordName
                        || refused.ErrorStatus == ErrorStatus.InvalidInput
                    ) { }
            }
        }

        /// <summary>
        /// Puts a style in no drawing back to nothing: no name, no element, no cap or fill, ends at 90 degrees.
        /// </summary>
        /// <exception cref="Runtime.Exception">
        /// eNotImplementedYet for a style in a drawing, which is not left without elements.
        /// </exception>
        public void Reset()
        {
            RequireWrite();

            if (_draft == null)
            {
                throw new Exception(
                    ErrorStatus.NotImplementedYet,
                    "A multiline style in a drawing keeps one element or more."
                );
            }

            _draft = new Draft();
            _draft.Settings.StartAngle = Math.PI / 2.0;
            _draft.Settings.EndAngle = Math.PI / 2.0;
        }

        // Whether a multiline of the drawing is drawn by the style.
        internal bool IsDrawnBy => _draft == null && CadCommands.MlineStyleUsed(Home.Drawing, Own);

        // The elements, a list of the caller's own.
        internal List<MlineStyleElement> Read()
        {
            if (_draft is { } draft)
            {
                return new List<MlineStyleElement>(draft.Elements);
            }

            return Own
                .Elements.Select(e => new MlineStyleElement(e.Offset, Color.Of(e.Color), LinetypeId(e.Linetype)))
                .ToList();
        }

        internal void Write(List<MlineStyleElement> elements)
        {
            RequireWrite();

            if (_draft is { } draft)
            {
                draft.Elements = elements;
                return;
            }

            Apply(_ => { }, elements);
        }

        // Puts a style in no drawing into the dictionary of multiline styles under a key.
        internal DxfDBObject PutInto(DBDictionary dictionary, string key)
        {
            Database home = dictionary.Database;
            DxfDatabase drawing = home.Drawing;

            if (_draft == null || !ReferenceEquals(dictionary.Dxf, drawing.MLStyleDictionary))
            {
                throw new Exception(
                    ErrorStatus.NotImplementedYet,
                    "A multiline style goes into the dictionary of its own."
                );
            }

            DxfMlineStyleSettings settings = Settled(_draft.Settings, _draft.Elements, home);
            string name = _draft.Name;
            DxfMlineStyle made = null;
            Refusals.Run(() => made = drawing.AddMlineStyle(key, settings));
            _draft = null;

            // The record keeps the name the style was given, the dictionary the key; a name that is another style's key
            // is not given, and the record has the key's.
            if (
                name.Length > 0
                && !string.Equals(name, made.Name, StringComparison.OrdinalIgnoreCase)
                && !drawing.MLStyleDictionary.Contains(name)
                && SymbolUtilityServices.IsName(name, false)
            )
            {
                Renamed(drawing, made, key, name);
            }

            return made;
        }

        private DxfMlineStyleSettings Settings => _draft?.Settings ?? Own.GetSettings();

        private void Set(Action<DxfMlineStyleSettings> write)
        {
            RequireWrite();

            if (_draft is { } draft)
            {
                write(draft.Settings);
                return;
            }

            Apply(write, null);
        }

        // Writes the record anew with what is changed, and the elements where given.
        private void Apply(Action<DxfMlineStyleSettings> write, List<MlineStyleElement> elements)
        {
            DxfMlineStyleSettings settings = Own.GetSettings();
            write(settings);
            Loadable(settings);

            if (elements != null)
            {
                settings = Settled(settings, elements, Home);
            }

            Change<DxfMlineStyle>(style => style.Apply(settings));
        }

        private static DxfMlineStyleSettings Settled(
            DxfMlineStyleSettings from,
            List<MlineStyleElement> elements,
            Database drawing
        )
        {
            if (elements.Count == 0)
            {
                throw new Exception(
                    ErrorStatus.InvalidInput,
                    "A multiline style in a drawing has one element or more: add them before DBDictionary.SetAt."
                );
            }

            var settings = new DxfMlineStyleSettings();
            Copy(from, settings);
            Loadable(settings);
            settings.Elements.Clear();

            foreach (MlineStyleElement element in elements)
            {
                if (!ReferenceEquals(element.LinetypeId.Database, drawing))
                {
                    throw new Exception(ErrorStatus.WrongDatabase);
                }

                DxfLinetypeTableRecord linetype =
                    drawing.Find(element.LinetypeId.Number) as DxfLinetypeTableRecord
                    ?? throw new Exception(ErrorStatus.InvalidInput);
                settings.Elements.Add(new DxfMlineStyleElement(element.Offset, element.Color.ToDxf(), linetype.Name));
            }

            return settings;
        }

        // A new style's angles are nought, which AutoCAD 2021 refuses a whole DXF for ("Bad mlstyle start angle"): a
        // style in a drawing has square ends for them.
        private static void Loadable(DxfMlineStyleSettings settings)
        {
            if (settings.StartAngle == 0.0)
            {
                settings.StartAngle = Math.PI / 2.0;
            }

            if (settings.EndAngle == 0.0)
            {
                settings.EndAngle = Math.PI / 2.0;
            }
        }

        // All but the elements.
        private static void Copy(DxfMlineStyleSettings from, DxfMlineStyleSettings to)
        {
            to.Description = from.Description;
            to.Filled = from.Filled;
            to.FillColor = from.FillColor;
            to.StartAngle = from.StartAngle;
            to.EndAngle = from.EndAngle;
            to.ShowMiters = from.ShowMiters;
            to.StartSquareCap = from.StartSquareCap;
            to.StartInnerArcs = from.StartInnerArcs;
            to.StartRoundCap = from.StartRoundCap;
            to.EndSquareCap = from.EndSquareCap;
            to.EndInnerArcs = from.EndInnerArcs;
            to.EndRoundCap = from.EndRoundCap;
        }

        private static double Angle(double value)
        {
            const double least = 10.0 * Math.PI / 180.0;
            return value >= least - 1e-10 && value <= Math.PI - least + 1e-10
                ? value
                : throw new Exception(ErrorStatus.InvalidInput);
        }

        private void Rename(string name)
        {
            string key = Home.Drawing.MLStyleDictionary.NameAt(Own);
            DxfMlineStyle own = Own;
            Change<DxfMlineStyle>(_ => Renamed(Home.Drawing, own, key, name));
        }

        // The library renames the entry with the record: the entry is given its key back.
        private static void Renamed(DxfDatabase drawing, DxfMlineStyle style, string key, string name)
        {
            DxfDBDictionary styles = drawing.MLStyleDictionary;

            if (styles.Contains(name) && !string.Equals(key, name, StringComparison.OrdinalIgnoreCase))
            {
                throw new Exception(ErrorStatus.DuplicateRecordName);
            }

            Refusals.Run(() =>
            {
                drawing.RenameMlineStyle(key, name);

                if (!string.Equals(key, name, StringComparison.OrdinalIgnoreCase))
                {
                    styles.SetName(name, key);
                }
            });
        }

        private ObjectId LinetypeId(string name)
        {
            DxfLinetypeTable table = Home.Drawing.LinetypeTable;
            return table.Has(name) ? Home.IdOf(table[name]) : ObjectId.Null;
        }
    }
}
