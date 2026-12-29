using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.LayerManager
{
    /// <summary>
    /// A layer filter, as AutoCAD's <c>LayerFilter</c>: a name, an expression such as <c>NAME=="A*" AND OFF=="False"</c> and
    /// the filters nested in it. The tree <c>Database.LayerFilters</c> gives is a copy: what is changed in it is in the drawing
    /// once the tree is set back.
    /// </summary>
    public partial class LayerFilter : RXObject
    {
        private readonly LayerFilterCollection _nested;
        private string _name = string.Empty;
        private string _expression = string.Empty;

        // The expression read once; null where it is not read yet, or is no expression.
        private CadLayerExpression _parsed;
        private bool _read;

        /// <summary>Makes a filter with no name and no expression, which every layer passes.</summary>
        public LayerFilter() => _nested = new LayerFilterCollection(this);

        // The drawing the filter was read from, which the layers in use and the plot styles are asked of.
        internal Database Home { get; set; }

        // A filter AutoCAD makes: All and those nested in it, which the drawing keeps none of.
        internal bool IsFixed { get; set; }

        internal bool IsTop { get; set; }

        // What a filter of external references lets through, by the layer's name; null for any other.
        internal Func<string, bool> Holds { get; set; }

        // The image of a filter AutoCAD makes; null for that of the filter's kind.
        internal int? Image { get; set; }

        /// <summary>Gets or sets the name; a filter may have the name of another. eNotApplicable for a fixed one.</summary>
        public string Name
        {
            get => _name;
            set
            {
                if (IsFixed)
                {
                    throw new Exception(ErrorStatus.NotApplicable, "A filter AutoCAD makes keeps its name.");
                }

                _name = value ?? throw new Exception(ErrorStatus.InvalidInput);
            }
        }

        /// <summary>Gets the filter this one is nested in; null for one that is in none.</summary>
        public LayerFilter Parent { get; internal set; }

        /// <summary>Gets the filters nested in this one.</summary>
        public LayerFilterCollection NestedFilters => _nested;

        /// <summary>Gets whether a tool may delete the filter: false for one AutoCAD makes.</summary>
        public bool AllowDelete => !IsFixed;

        /// <summary>Gets whether a tool may rename the filter: false for one AutoCAD makes.</summary>
        public bool AllowRename => !IsFixed;

        /// <summary>Gets whether filters may be nested in this one: in All, and in none of the others AutoCAD makes.</summary>
        public bool AllowNested => IsTop || !IsFixed;

        /// <summary>Gets whether AutoCAD makes the filter rather than the drawing keeping it.</summary>
        public bool DynamicallyGenerated => IsFixed;

        /// <summary>Gets whether the filter names its layers: a group, or a filter of external references.</summary>
        public bool IsIdFilter => this is LayerGroup || Holds != null;

        /// <summary>Gets whether the filter stands for a class whose program is not loaded: false, as no such filter is read.</summary>
        public bool IsProxy => false;

        /// <summary>
        /// Gets or sets the expression; null clears it. It is kept as written. eInvalidInput for an empty text or one AutoCAD
        /// refuses, such as <c>NAME="A"</c> or a quote left open; eNotApplicable for a group.
        /// </summary>
        public string FilterExpression
        {
            get => _expression;
            set
            {
                if (this is LayerGroup)
                {
                    throw new Exception(ErrorStatus.NotApplicable, "A group filter has layers and no expression.");
                }

                if (value != null && !Accepts(value))
                {
                    throw new Exception(ErrorStatus.InvalidInput);
                }

                Keep(value ?? string.Empty);
            }
        }

        /// <summary>Gets the image the filter is shown with, by its number in AutoCAD's list of images; there is no list here.</summary>
        public LayerFilterDisplayImages DisplayImages
        {
            get
            {
                int image = Image ?? (this is LayerGroup ? 27 : 29);
                return new LayerFilterDisplayImages(IntPtr.Zero, image, image + 1);
            }
        }

        /// <summary>
        /// Gets whether a layer passes the filter and every filter it is nested in, as the list of the Layer Properties
        /// palette shows them.
        /// </summary>
        /// <param name="layer">The layer.</param>
        /// <returns>True where it does.</returns>
        public bool Filter(LayerTableRecord layer)
        {
            var record = (DxfLayerTableRecord)(layer ?? throw new NullReferenceException()).Dxf;
            CadLayerFilterContext context = null;

            for (LayerFilter each = this; each != null; each = each.Parent)
            {
                if (each is LayerGroup group)
                {
                    if (layer.ObjectId.IsNull || !group.LayerIds.Contains(layer.ObjectId))
                    {
                        return false;
                    }
                }
                else if (each.Holds != null)
                {
                    if (!each.Holds(record.Name))
                    {
                        return false;
                    }
                }
                else if (each._expression.Length > 0)
                {
                    // A layer of no drawing under a filter of none is read on a drawing with nothing in it.
                    context ??= new CadLayerFilterContext(
                        (each.Home ?? Home ?? layer.Database ?? HostApplicationServices.WorkingDatabase)?.Drawing
                            ?? new DxfDatabase("AC1032")
                    );

                    if (each.Parsed()?.Matches(record, context) != true)
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        /// <summary>
        /// Gets whether another filter lets the same through by the same means: the class and the expression, the case of
        /// letters counted; not the name, and not the filters nested.
        /// </summary>
        /// <param name="otherFilter">The other.</param>
        /// <returns>True where it does; false for null.</returns>
        public virtual bool CompareTo(LayerFilter otherFilter) =>
            otherFilter != null
            && otherFilter.GetType() == GetType()
            && string.Equals(_expression, otherFilter._expression, StringComparison.Ordinal);

        /// <summary>
        /// Gets the expression as alternatives (OR), each the rules a layer passes all of (AND); empty where the text cannot be
        /// read.
        /// </summary>
        /// <returns>The alternatives.</returns>
        /// <exception cref="ArgumentNullException">Thrown where there is no expression, as AutoCAD does.</exception>
        /// <exception cref="NullReferenceException">Thrown for a group, as AutoCAD does.</exception>
        public AndExpression[] GetFilterExpressionTree()
        {
            if (this is LayerGroup)
            {
                throw new NullReferenceException();
            }

            if (_expression.Length == 0)
            {
                throw new ArgumentNullException("source");
            }

            return Parsed()
                ?.Alternatives.Where(a => a.Count > 0)
                .Select(a => new AndExpression(
                    a.Select(r => new RelationalExpression(r.Written, r.Negated ? "~" + r.Pattern : r.Pattern))
                        .ToArray()
                ))
                .ToArray()
                ?? Array.Empty<AndExpression>();
        }

        /// <summary>Makes the filters a filter makes of itself. None of the filters here makes any, so there is nothing to do.</summary>
        public void GenerateNested() { }

        internal void Keep(string expression)
        {
            _expression = expression;
            _read = false;
        }

        internal void Named(string name) => _name = name;

        private CadLayerExpression Parsed()
        {
            if (!_read)
            {
                CadLayerExpression.TryParse(_expression, out _parsed);
                _read = true;
            }

            return _parsed;
        }

        // What AutoCAD 2021 refuses: nothing but blanks, a quote or a bracket left open, a sign that is no == and no !=, and
        // a == with nothing before it or after it. Other words that are no expression it takes, and so do we.
        private static bool Accepts(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return false;
            }

            bool quoted = false;
            bool operand = false;
            bool wanted = false;
            int depth = 0;

            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];

                if (quoted)
                {
                    quoted = c != '"';
                    continue;
                }

                if (char.IsWhiteSpace(c))
                {
                    continue;
                }

                if ((c == '=' || c == '!') && i + 1 < text.Length && text[i + 1] == '=')
                {
                    if (!operand)
                    {
                        return false;
                    }

                    i++;
                    operand = false;
                    wanted = true;
                    continue;
                }

                if (c == '=' || c == '~')
                {
                    return false;
                }

                wanted = false;
                operand = c != '(';
                quoted = c == '"';
                depth +=
                    c == '(' ? 1
                    : c == ')' ? -1
                    : 0;

                if (depth < 0)
                {
                    return false;
                }
            }

            return !quoted && !wanted && depth == 0;
        }
    }

    /// <summary>A layer filter that names its layers, as AutoCAD's <c>LayerGroup</c>.</summary>
    public class LayerGroup : LayerFilter
    {
        /// <summary>Makes a group with no name and no layers.</summary>
        public LayerGroup() { }

        /// <summary>Gets the layers of the group.</summary>
        public LayerCollection LayerIds { get; } = new LayerCollection();

        /// <inheritdoc/>
        public override bool CompareTo(LayerFilter otherFilter) =>
            otherFilter is LayerGroup group
            && group.GetType() == GetType()
            && LayerIds.Count == group.LayerIds.Count
            && LayerIds.Cast<ObjectId>().All(group.LayerIds.Contains);
    }

    /// <summary>The filters nested in one, as AutoCAD's <c>LayerFilterCollection</c>.</summary>
    public sealed class LayerFilterCollection : ICollection
    {
        private readonly List<LayerFilter> _filters = new List<LayerFilter>();
        private readonly LayerFilter _owner;

        internal LayerFilterCollection(LayerFilter owner) => _owner = owner;

        /// <summary>Gets how many there are.</summary>
        public int Count => _filters.Count;

        /// <summary>Gets a filter by its place; eInvalidIndex past the last.</summary>
        /// <param name="index">The place.</param>
        /// <returns>The filter.</returns>
        public LayerFilter this[int index] =>
            index >= 0 && index < _filters.Count ? _filters[index] : throw new Exception(ErrorStatus.InvalidIndex);

        /// <summary>
        /// Nests a filter, last. ArgumentException for one that is nested already, here or elsewhere, or that holds this one;
        /// eNotApplicable under a filter AutoCAD makes other than All.
        /// </summary>
        /// <param name="value">The filter.</param>
        public void Add(LayerFilter value)
        {
            if (value == null)
            {
                throw new NullReferenceException();
            }

            if (!_owner.AllowNested || value.IsFixed)
            {
                throw new Exception(ErrorStatus.NotApplicable);
            }

            for (LayerFilter above = _owner; above != null; above = above.Parent)
            {
                if (ReferenceEquals(above, value))
                {
                    throw new ArgumentException("A filter is not nested in itself.", nameof(value));
                }
            }

            if (value.Parent != null)
            {
                throw new ArgumentException("The filter is nested already.", nameof(value));
            }

            Put(value);
        }

        /// <summary>Takes a filter out; ArgumentException for one not here, eNotApplicable for one AutoCAD makes.</summary>
        /// <param name="value">The filter.</param>
        public void Remove(LayerFilter value)
        {
            int at = _filters.IndexOf(value);

            if (at < 0)
            {
                throw new ArgumentException("The filter is not nested here.", nameof(value));
            }

            RemoveAt(at);
        }

        /// <summary>Takes out the filters from the last on; eNotApplicable once one AutoCAD makes is met.</summary>
        public void Clear()
        {
            while (_filters.Count > 0)
            {
                RemoveAt(_filters.Count - 1);
            }
        }

        /// <summary>Gets whether a filter is here.</summary>
        /// <param name="value">The filter.</param>
        /// <returns>True where it is.</returns>
        public bool Contains(LayerFilter value) => _filters.Contains(value);

        /// <summary>Copies the filters into an array.</summary>
        /// <param name="array">The array.</param>
        /// <param name="index">Where the first goes.</param>
        public void CopyTo(LayerFilter[] array, int index) => _filters.CopyTo(array, index);

        /// <summary>Walks the filters.</summary>
        /// <returns>The walker.</returns>
        public IEnumerator GetEnumerator() => _filters.GetEnumerator();

        bool ICollection.IsSynchronized => false;

        object ICollection.SyncRoot => this;

        void ICollection.CopyTo(Array array, int index) => ((ICollection)_filters).CopyTo(array, index);

        // Nests one without the checks of a tool's: how the filters AutoCAD makes come to their place.
        internal void Put(LayerFilter value)
        {
            value.Parent = _owner;
            value.Home ??= _owner.Home;
            _filters.Add(value);
        }

        private void RemoveAt(int at)
        {
            if (_filters[at].IsFixed)
            {
                throw new Exception(ErrorStatus.NotApplicable, "A filter AutoCAD makes is not deleted.");
            }

            _filters[at].Parent = null;
            _filters.RemoveAt(at);
        }
    }

    /// <summary>The layers of a group, as AutoCAD's <c>LayerCollection</c>: each id once, whatever it names.</summary>
    public sealed class LayerCollection : ICollection
    {
        private readonly List<ObjectId> _ids = new List<ObjectId>();
        private readonly HashSet<ObjectId> _held = new HashSet<ObjectId>();

        internal LayerCollection() { }

        /// <summary>Gets how many there are.</summary>
        public int Count => _ids.Count;

        /// <summary>Gets an id by its place; eInvalidIndex past the last.</summary>
        /// <param name="index">The place.</param>
        /// <returns>The id.</returns>
        public ObjectId this[int index] =>
            index >= 0 && index < _ids.Count ? _ids[index] : throw new Exception(ErrorStatus.InvalidIndex);

        /// <summary>Puts a layer in, once.</summary>
        /// <param name="value">The layer.</param>
        public void Add(ObjectId value)
        {
            if (_held.Add(value))
            {
                _ids.Add(value);
            }
        }

        /// <summary>Takes a layer out; eInvalidInput for one not here.</summary>
        /// <param name="value">The layer.</param>
        public void Remove(ObjectId value)
        {
            if (!_held.Remove(value))
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }

            _ids.Remove(value);
        }

        /// <summary>Takes every layer out.</summary>
        public void Clear()
        {
            _ids.Clear();
            _held.Clear();
        }

        /// <summary>Gets whether a layer is here.</summary>
        /// <param name="value">The layer.</param>
        /// <returns>True where it is.</returns>
        public bool Contains(ObjectId value) => _held.Contains(value);

        /// <summary>Copies the ids into an array.</summary>
        /// <param name="array">The array.</param>
        /// <param name="index">Where the first goes.</param>
        public void CopyTo(ObjectId[] array, int index) => _ids.CopyTo(array, index);

        /// <summary>Walks the ids.</summary>
        /// <returns>The walker.</returns>
        public IEnumerator GetEnumerator() => _ids.GetEnumerator();

        bool ICollection.IsSynchronized => false;

        object ICollection.SyncRoot => this;

        void ICollection.CopyTo(Array array, int index) => ((ICollection)_ids).CopyTo(array, index);
    }

    /// <summary>The tree of a drawing's layer filters, as AutoCAD's <c>LayerFilterTree</c>.</summary>
    public struct LayerFilterTree
    {
        /// <summary>Makes a tree.</summary>
        /// <param name="root">The filter All, which the others are nested in.</param>
        /// <param name="current">The filter the palette shows; null for none.</param>
        public LayerFilterTree(LayerFilter root, LayerFilter current)
        {
            Root = root;
            Current = current;
        }

        /// <summary>Gets the filter All.</summary>
        public LayerFilter Root { get; }

        /// <summary>Gets the filter the drawing marks as current; null for none.</summary>
        public LayerFilter Current { get; }
    }

    /// <summary>One alternative of an expression, as AutoCAD's <c>AndExpression</c>: the rules a layer passes all of.</summary>
    public sealed class AndExpression
    {
        private readonly RelationalExpression[] _rules;

        internal AndExpression(RelationalExpression[] rules) => _rules = rules;

        /// <summary>Gets the rules.</summary>
        /// <returns>The rules.</returns>
        public RelationalExpression[] GetRelationalExpressions() => (RelationalExpression[])_rules.Clone();
    }

    /// <summary>One rule of an expression, as AutoCAD's <c>RelationalExpression</c>: <c>NAME=="A*"</c>.</summary>
    public sealed class RelationalExpression
    {
        internal RelationalExpression(string variable, string constant)
        {
            Variable = variable;
            Constant = constant;
        }

        /// <summary>Gets the property, as written.</summary>
        public string Variable { get; }

        /// <summary>Gets the pattern; one of != begins with ~.</summary>
        public string Constant { get; }
    }

    /// <summary>The images of a filter, as AutoCAD's <c>LayerFilterDisplayImages</c>: numbers in a list of images.</summary>
    public struct LayerFilterDisplayImages
    {
        /// <summary>Makes the images.</summary>
        /// <param name="imageListHandle">The list.</param>
        /// <param name="imageIndex">The image.</param>
        /// <param name="selectedImageIndex">The image of the filter chosen.</param>
        public LayerFilterDisplayImages(IntPtr imageListHandle, int imageIndex, int selectedImageIndex)
        {
            ImageListHandle = imageListHandle;
            ImageIndex = imageIndex;
            SelectedImageIndex = selectedImageIndex;
        }

        /// <summary>Gets the list of images; zero here.</summary>
        public IntPtr ImageListHandle { get; }

        /// <summary>Gets the image.</summary>
        public int ImageIndex { get; }

        /// <summary>Gets the image of the filter chosen.</summary>
        public int SelectedImageIndex { get; }
    }
}
