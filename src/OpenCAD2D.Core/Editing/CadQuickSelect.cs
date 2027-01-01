using System;
using System.Collections.Generic;
using System.Globalization;
using GeometryHelper;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>The operators of Quick Select, as AutoCAD's dialog offers them.</summary>
    public enum CadQuickSelectOperator
    {
        /// <summary>= Equals: the value the same; numbers within the tolerance of a point, texts of either case.</summary>
        EqualTo,

        /// <summary>&lt;&gt; Not Equal: the value not the same.</summary>
        NotEqualTo,

        /// <summary>&gt; Greater than: a number above the value.</summary>
        GreaterThan,

        /// <summary>&lt; Less than: a number below the value.</summary>
        LessThan,

        /// <summary>* Wildcard Match: the value matched as AutoCAD's wild-card patterns match, <c>WALL*</c> any text that begins WALL.</summary>
        Wildcard,

        /// <summary>Select All: every object of the type, whatever its value.</summary>
        SelectAll,
    }

    /// <summary>
    /// Quick Select (QSELECT), as AutoCAD's: the objects of a space, or of the selection, of one type or of every type
    /// (Multiple), whose property compares with a value as the operator says, included in a new selection or excluded from
    /// it, appended to the selection or in its place. The properties are the rows of the Properties panel
    /// (<see cref="CadProperties"/>), their values compared as the panel writes them: a line 500 long has the Length
    /// 500.0000, and Length &gt; 400 takes it.
    /// </summary>
    /// <remarks>
    /// Of a plan of 312 lines on layer WALLS among others, Line, Layer, = Equals, WALLS selects the 312: "312 item(s) selected."
    /// </remarks>
    public sealed class CadQuickSelect
    {
        /// <summary>The object type that stands for every type, as AutoCAD's Multiple.</summary>
        public const string Multiple = "Multiple"; // not translated: a public constant, compared with and handed to programs

        private static readonly string[] GeneralLabels =
        {
            CadTexts.Get("cmd.quick-select.color"),
            CadTexts.Get("cmd.quick-select.layer"),
            CadTexts.Get("cmd.quick-select.linetype"),
            CadTexts.Get("cmd.quick-select.linetype-scale"),
            CadTexts.Get("cmd.quick-select.plot-style"),
            CadTexts.Get("cmd.quick-select.lineweight"),
            CadTexts.Get("cmd.quick-select.transparency"),
            CadTexts.Get("cmd.quick-select.hyperlink"),
        };

        private static readonly HashSet<string> TextProperties = new HashSet<string>(StringComparer.Ordinal)
        {
            CadTexts.Get("cmd.quick-select.layer"),
            CadTexts.Get("cmd.quick-select.linetype"),
            CadTexts.Get("cmd.quick-select.lineweight"),
            CadTexts.Get("cmd.quick-select.plot-style"),
            CadTexts.Get("cmd.quick-select.contents"),
            CadTexts.Get("cmd.quick-select.text"),
            CadTexts.Get("cmd.quick-select.style"),
            CadTexts.Get("cmd.quick-select.name"),
            CadTexts.Get("cmd.quick-select.block-name"),
            CadTexts.Get("cmd.quick-select.pattern-name"),
            CadTexts.Get("cmd.quick-select.table-style"),
            CadTexts.Get("cmd.quick-select.dim-style"),
            CadTexts.Get("cmd.quick-select.multileader-style"),
            CadTexts.Get("cmd.quick-select.text-override"),
            CadTexts.Get("cmd.quick-select.tag"),
            CadTexts.Get("cmd.quick-select.prompt"),
            CadTexts.Get("cmd.quick-select.hyperlink"),
            CadTexts.Get("cmd.quick-select.image-name"),
            CadTexts.Get("cmd.quick-select.saved-path"),
        };

        private readonly CadDocument _document;
        private readonly List<DxfEntity> _scope = new List<DxfEntity>();
        private readonly Func<DxfEntity, bool, List<CadPropertyRow>> _rows;
        private readonly Func<DxfEntity, string, bool, string> _value;
        private readonly Dictionary<string, IReadOnlyList<string>> _properties = new Dictionary<
            string,
            IReadOnlyList<string>
        >(StringComparer.Ordinal);

        /// <summary>Makes a Quick Select over the objects of a space, or of some of them.</summary>
        /// <param name="document">The document.</param>
        /// <param name="space">The space, Apply to: Entire drawing taking its objects; null for the space worked in, model space through a viewport.</param>
        /// <param name="current">The handles of Apply to: Current selection; null for the whole space.</param>
        /// <exception cref="ArgumentNullException">Thrown when the document is null.</exception>
        public CadQuickSelect(CadDocument document, CadSpace space = null, IEnumerable<string> current = null)
        {
            _document = document ?? throw new ArgumentNullException(nameof(document));
            Space = space ?? document.WorkingSpace;
            _rows = CadProperties.RowReader(document.Database, document);
            _value = CadProperties.ValueReader(document.Database, document);
            HashSet<string> frozen = FrozenLayers(document, Space);

            if (current == null)
            {
                foreach (DxfEntity entity in Space.Block)
                {
                    if (entity.Handle != null && IsSelectable(entity, frozen))
                    {
                        _scope.Add(entity);
                    }
                }
            }
            else
            {
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var handles = new List<string>();

                foreach (string handle in current)
                {
                    if (!string.IsNullOrEmpty(handle) && seen.Add(handle))
                    {
                        handles.Add(handle);
                    }
                }

                handles.Sort(CompareHandles);

                foreach (string handle in handles)
                {
                    DxfEntity entity = document.FindEntity(handle);

                    if (entity != null && document.FindSpace(handle) == Space && IsSelectable(entity, frozen))
                    {
                        _scope.Add(entity);
                    }
                }
            }
        }

        /// <summary>Layers frozen globally or frozen in the active viewport of the space.</summary>
        private static HashSet<string> FrozenLayers(CadDocument document, CadSpace space)
        {
            var frozen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (DxfLayerTableRecord layer in document.Database.LayerTable)
            {
                if (layer.IsFrozen)
                {
                    frozen.Add(layer.Name);
                }
            }

            if (space == document.ModelSpace)
            {
                ISet<string> viewportFrozen = CadViewportSnap.FrozenIn(document.ActiveViewport);

                if (viewportFrozen != null)
                {
                    frozen.UnionWith(viewportFrozen);
                }
            }

            return frozen;
        }

        /// <summary>Whether an object is selectable by Quick Select: not paper viewport 1, not hidden (group 60), and not on a frozen or viewport-frozen layer.</summary>
        private static bool IsSelectable(DxfEntity entity, HashSet<string> frozen)
        {
            if (entity is DxfViewport viewport && viewport.Number == 1)
            {
                return false;
            }

            if (!entity.Visible || CadTextBorders.IsBorder(entity))
            {
                return false;
            }

            return frozen.Count == 0 || !frozen.Contains(entity.Layer ?? "0");
        }

        /// <summary>Gets the space the objects are of.</summary>
        public CadSpace Space { get; }

        /// <summary>Gets how many objects are in scope.</summary>
        public int Count => _scope.Count;

        /// <summary>Gets the types of the objects in scope as the Properties panel names them (Line, Circle, MText), in ordinal order, after <see cref="Multiple"/> where there are any.</summary>
        public IReadOnlyList<string> ObjectTypes
        {
            get
            {
                var kinds = new SortedSet<string>(StringComparer.Ordinal);

                foreach (DxfEntity entity in _scope)
                {
                    kinds.Add(CadProperties.KindOf(entity));
                }

                var list = new List<string>();

                if (kinds.Count > 0)
                {
                    list.Add(Multiple);
                    list.AddRange(kinds);
                }

                return list;
            }
        }

        /// <summary>
        /// Gets the properties of a type, as the Properties panel lists them across the distinct row shapes of that type in
        /// scope (preserving Properties panel order); the General ones alone for <see cref="Multiple"/>.
        /// </summary>
        /// <param name="objectType">The type.</param>
        /// <returns>The labels; empty for a type no object in scope is of.</returns>
        public IReadOnlyList<string> PropertiesOf(string objectType)
        {
            if (objectType == Multiple)
            {
                return _scope.Count > 0 ? GeneralLabels : Array.Empty<string>();
            }

            if (objectType == null)
            {
                return Array.Empty<string>();
            }

            if (_properties.TryGetValue(objectType, out IReadOnlyList<string> cached))
            {
                return cached;
            }

            var seen = new HashSet<string>(StringComparer.Ordinal);
            var labels = new List<string>();
            HashSet<string> sampledShapes = null;

            foreach (DxfEntity entity in _scope)
            {
                if (CadProperties.KindOf(entity) != objectType)
                {
                    continue;
                }

                string shape = ShapeKey(entity, out int maxShapes);

                if (shape == null)
                {
                    MergeLabels(labels, seen, _rows(entity, true).ConvertAll(r => r.Label));
                    break;
                }

                sampledShapes = sampledShapes ?? new HashSet<string>(StringComparer.Ordinal);

                if (sampledShapes.Add(shape))
                {
                    MergeLabels(labels, seen, _rows(entity, true).ConvertAll(r => r.Label));

                    if (maxShapes > 0 && sampledShapes.Count >= maxShapes)
                    {
                        break;
                    }
                }
            }

            IReadOnlyList<string> result = labels.Count == 0 ? Array.Empty<string>() : labels;
            _properties[objectType] = result;
            return result;
        }

        /// <summary>
        /// Distinct property-row shape signature of an entity within its <see cref="CadProperties.KindOf"/> kind: null when
        /// every entity of the kind always has the same row labels (so sampling one entity suffices).
        /// </summary>
        private static string ShapeKey(DxfEntity entity, out int maxShapes)
        {
            maxShapes = 0;

            switch (entity)
            {
                case DxfDBText _:
                case DxfMText _:
                case DxfDimension _:
                case DxfLeader _:
                case DxfTolerance _:
                    maxShapes = 2;
                    return entity.Annotative == DxfAnnotativeStates.True ? "A1" : "A0";
                case DxfHatch hatch:
                {
                    maxShapes = 8;
                    int pat =
                        hatch.IsGradient ? 2
                        : hatch.IsSolidFill ? 1
                        : hatch.PatternType == DxfHatchPatternType.UserDefined ? 3
                        : 0;
                    int anno = hatch.Annotative == DxfAnnotativeStates.True ? 1 : 0;
                    return "H"
                        + pat.ToString(CultureInfo.InvariantCulture)
                        + anno.ToString(CultureInfo.InvariantCulture);
                }
                case DxfMLeader mleader:
                {
                    maxShapes = 6;
                    int ct = (int)mleader.ContentType;
                    int dir =
                        mleader.ContentType == DxfContentType.MTextContent ? (int)mleader.TextAttachmentDirection : 0;
                    int anno = mleader.Annotative == DxfAnnotativeStates.True ? 1 : 0;
                    return "M"
                        + ct.ToString(CultureInfo.InvariantCulture)
                        + dir.ToString(CultureInfo.InvariantCulture)
                        + anno.ToString(CultureInfo.InvariantCulture);
                }
                case DxfBlockReference block:
                {
                    string name = block.Name ?? string.Empty;
                    string anno = block.Annotative == DxfAnnotativeStates.True ? "1" : "0";

                    if (block.AttributeCollection.Count == 0)
                    {
                        return "B:" + name + ":" + anno;
                    }

                    // Distinct inserts of the same block may carry different attribute tags; include their tag set.
                    var tags = new List<string>(block.AttributeCollection.Count);

                    foreach (DxfAttributeReference attr in block.AttributeCollection)
                    {
                        if (!attr.IsErased && !string.IsNullOrEmpty(attr.Tag))
                        {
                            tags.Add(attr.Tag);
                        }
                    }

                    return "B:" + name + ":" + anno + ":" + string.Join("|", tags);
                }
                case DxfUnknownEntity unknown:
                    maxShapes = 2;
                    return unknown.DxfName == "REGION"
                        ? (unknown.GetRegionShape() != null ? "R1" : "R0")
                        : unknown.DxfName;
                default:
                    return null;
            }
        }

        /// <summary>Merges a sample entity's row labels into the union list while keeping Properties panel order.</summary>
        private static void MergeLabels(List<string> merged, HashSet<string> seen, IReadOnlyList<string> sample)
        {
            int insertAt = 0;

            foreach (string label in sample)
            {
                if (seen.Add(label))
                {
                    merged.Insert(insertAt, label);
                    insertAt++;
                }
                else
                {
                    int existing = merged.IndexOf(label);

                    if (existing >= insertAt)
                    {
                        insertAt = existing + 1;
                    }
                }
            }
        }

        /// <summary>
        /// Gets the values in use of a property that Value offers as a list (Color, Layer, Linetype, Lineweight) among the
        /// objects of a type in scope, in ordinal order, letters of either case together; empty for one whose value is typed.
        /// </summary>
        /// <param name="objectType">The type, or <see cref="Multiple"/>.</param>
        /// <param name="property">The property.</param>
        /// <returns>The values.</returns>
        public IReadOnlyList<string> ValuesOf(string objectType, string property)
        {
            if (!IsListed(property))
            {
                return Array.Empty<string>();
            }

            var values = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (DxfEntity entity in OfType(objectType))
            {
                string value = ValueOf(entity, property);

                if (value != null)
                {
                    values.Add(value);
                }
            }

            var sorted = new List<string>(values);
            return sorted;
        }

        /// <summary>Gets whether Value lists the values of a property rather than taking one typed: Color, Layer, Linetype and Lineweight.</summary>
        /// <param name="property">The property.</param>
        /// <returns>Whether it is listed.</returns>
        public static bool IsListed(string property) =>
            property == "Color" || property == "Layer" || property == "Linetype" || property == "Lineweight";

        /// <summary>
        /// Gets the objects that match: those of the type whose property compares with the value as the operator says, or with
        /// <paramref name="include"/> false every object in scope that does not match; in ordinal order of their handles.
        /// </summary>
        /// <param name="objectType">The type, or <see cref="Multiple"/>.</param>
        /// <param name="property">The property; any for <see cref="CadQuickSelectOperator.SelectAll"/>.</param>
        /// <param name="op">The operator.</param>
        /// <param name="value">The value, as the Properties panel writes it.</param>
        /// <param name="include">True for Include in new selection set, false for Exclude.</param>
        /// <param name="tolerance">The tolerance numbers are compared within: its <see cref="Tolerance.EqualPoint"/>.</param>
        /// <returns>The handles.</returns>
        public IReadOnlyList<string> Match(
            string objectType,
            string property,
            CadQuickSelectOperator op,
            string value,
            bool include,
            Tolerance tolerance
        )
        {
            var found = new List<string>();
            double within = tolerance.EqualPoint;
            bool numeric = property == null || !TextProperties.Contains(property);
            double wanted = 0.0;
            bool hasNumber = numeric && TryNumber(value, out wanted);
            System.Text.RegularExpressions.Regex pattern =
                op == CadQuickSelectOperator.Wildcard ? CadWildcard.ToRegex(value ?? string.Empty, true, true) : null;

            foreach (DxfEntity entity in _scope)
            {
                bool matches;

                if (objectType != Multiple && CadProperties.KindOf(entity) != objectType)
                {
                    matches = false;
                }
                else if (op == CadQuickSelectOperator.SelectAll)
                {
                    matches = true;
                }
                else
                {
                    string own = ValueOf(entity, property);
                    matches =
                        own != null
                        && Compare(own, op, value ?? string.Empty, numeric, hasNumber, wanted, within, pattern);
                }

                if (matches == include)
                {
                    found.Add(entity.Handle);
                }
            }

            found.Sort(CompareHandles);
            return found;
        }

        /// <summary>
        /// Applies a match to the document's selection, as OK does: appended to it, or in its place; and says
        /// "N item(s) selected." of the selection made.
        /// </summary>
        /// <param name="matched">The handles <see cref="Match"/> gave.</param>
        /// <param name="append">Whether Append to current selection set is ticked.</param>
        /// <returns>The line for the command line.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the handles are null.</exception>
        public string Apply(IReadOnlyList<string> matched, bool append)
        {
            if (matched == null)
            {
                throw new ArgumentNullException(nameof(matched));
            }

            if (append)
            {
                _document.Selection.Add(matched);
            }
            else
            {
                _document.Selection.Set(matched);
            }

            return CadTexts.Plural("cmd.quick-select.items-selected", matched.Count);
        }

        /// <summary>Applies a match and remembers the resulting selection as the session's Previous set.</summary>
        internal string Apply(IReadOnlyList<string> matched, bool append, CadCommandSession session)
        {
            string line = Apply(matched, append);

            if (session != null && _document.Selection.Count > 0)
            {
                var remembered = new List<string>(_document.Selection.Handles);
                remembered.Sort(CompareHandles);
                session.RememberSelection(remembered);
            }

            return line;
        }

        private IEnumerable<DxfEntity> OfType(string objectType)
        {
            foreach (DxfEntity entity in _scope)
            {
                if (objectType == Multiple || CadProperties.KindOf(entity) == objectType)
                {
                    yield return entity;
                }
            }
        }

        /// <summary>The value of a property of an entity as the panel writes it; null for a property it has not.</summary>
        private string ValueOf(DxfEntity entity, string property)
        {
            bool general = Array.IndexOf(GeneralLabels, property) >= 0;

            return _value(entity, property, !general);
        }

        private static int CompareHandles(string a, string b)
        {
            int order = StringComparer.OrdinalIgnoreCase.Compare(a, b);
            return order != 0 ? order : StringComparer.Ordinal.Compare(a, b);
        }

        private static bool Compare(
            string own,
            CadQuickSelectOperator op,
            string value,
            bool numeric,
            bool hasNumber,
            double wanted,
            double within,
            System.Text.RegularExpressions.Regex pattern
        )
        {
            double ownNumber = 0.0;
            bool isNumber = numeric && TryNumber(own, out ownNumber);

            switch (op)
            {
                case CadQuickSelectOperator.EqualTo:
                case CadQuickSelectOperator.NotEqualTo:
                    bool same =
                        isNumber && hasNumber
                            ? Math.Abs(ownNumber - wanted) <= within
                            : string.Equals(own.Trim(), value.Trim(), StringComparison.OrdinalIgnoreCase);
                    return same == (op == CadQuickSelectOperator.EqualTo);
                case CadQuickSelectOperator.GreaterThan:
                    return isNumber && hasNumber && ownNumber - wanted > within;
                case CadQuickSelectOperator.LessThan:
                    return isNumber && hasNumber && wanted - ownNumber > within;
                case CadQuickSelectOperator.Wildcard:
                    return CadWildcard.IsMatch(pattern, own);
                default:
                    return true;
            }
        }

        private static bool TryNumber(string text, out double value) =>
            double.TryParse((text ?? string.Empty).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value)
            && !double.IsNaN(value)
            && !double.IsInfinity(value);
    }
}
