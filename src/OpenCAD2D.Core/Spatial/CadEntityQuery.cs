using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using OpenCAD2D.Remote;

namespace OpenCAD2D
{
    /// <summary>An entity of a space with its handle, as the query walks them: the drawing's own, or a copy a client read from an app.</summary>
    internal readonly struct CadQueryItem
    {
        public CadQueryItem(string handle, DxfEntity entity)
        {
            Handle = handle;
            Entity = entity;
        }

        /// <summary>Gets the handle in the drawing the entity is of, as <c>2F</c>.</summary>
        public string Handle { get; }

        /// <summary>Gets the entity; read it, never change it.</summary>
        public DxfEntity Entity { get; }
    }

    /// <summary>One word of an entity as <c>get_texts</c> lists it, with the numbers as the entity keeps them.</summary>
    internal sealed class CadTextPart
    {
        /// <summary>Gets or sets the kind: the entity's DXF name, or <c>ATTRIB</c> for an attribute of a block reference.</summary>
        public string Kind { get; set; }

        public string Layer { get; set; }

        /// <summary>Gets or sets the words as written, the codes of an MTEXT included.</summary>
        public string Text { get; set; }

        public string Style { get; set; }

        /// <summary>Gets or sets the tag of an attribute; null for the other kinds.</summary>
        public string Tag { get; set; }

        public double X { get; set; }

        public double Y { get; set; }

        public double Height { get; set; }

        /// <summary>Gets or sets the angle in radians.</summary>
        public double Rotation { get; set; }
    }

    /// <summary>
    /// What the query tools of the MCP server ask of a layout, kept once: which entities pass the filters (kind, layer, colour,
    /// linetype, a box, the words of a text, the style and type of a dimension, being like another entity), the rows of texts and
    /// dimensions, the groups with their order, and what a group adds up. The file backend runs it on its document, the app's
    /// <c>find</c> runs it on the app's document, and an app of an older version is run on the objects read from it, so the three
    /// give the same answer for the same drawing by construction.
    /// </summary>
    internal static class CadEntityQuery
    {
        /// <summary>The most groups an answer holds; more is refused.</summary>
        public const int MostGroups = 10000;

        private static readonly Tolerance Tol = new Tolerance(0.001, 1e-5);

        /// <summary>The keys rows are grouped by.</summary>
        public static readonly string[] GroupKeys = { "kind", "layer", "block", "color" };

        /// <summary>The properties <c>select_similar</c> compares.</summary>
        public static readonly string[] SimilarKeys = { "kind", "layer", "color", "linetype", "text_style", "block" };

        /// <summary>The layout the query is about, as the document names it: model space for no name or <c>Model</c>.</summary>
        /// <exception cref="ArgumentException">Thrown when the drawing has no layout of the name.</exception>
        public static CadSpace SpaceOf(CadDocument document, string layout)
        {
            if (string.IsNullOrEmpty(layout) || string.Equals(layout, "Model", StringComparison.OrdinalIgnoreCase))
            {
                return document.ModelSpace;
            }

            return document.EditorSpaceNamed(layout)
                ?? document.Spaces.FirstOrDefault(s =>
                    !s.IsBlockEditor && string.Equals(s.Name, layout, StringComparison.OrdinalIgnoreCase)
                )
                ?? throw new ArgumentException(
                    "The drawing " + document.Title + " has no layout named " + layout + "."
                );
        }

        /// <summary>Checks a request, with the words of the refusal a client reads.</summary>
        /// <exception cref="ArgumentException">Thrown for a request that cannot be answered.</exception>
        public static void Check(CadRemoteFindRequest request)
        {
            if (request.Skip < 0)
            {
                throw new ArgumentException("skip is nought or more.");
            }

            if (request.Take < 0 || request.Take > CadRemoteFindRequest.MostRows)
            {
                throw new ArgumentException("take is from 0 to " + CadRemoteFindRequest.MostRows + ".");
            }

            if (
                request.Rows != null
                && request.Rows != "entities"
                && request.Rows != "texts"
                && request.Rows != "dimensions"
            )
            {
                throw new ArgumentException("rows is entities, texts or dimensions.");
            }

            if (request.GroupBy != null && !GroupKeys.Contains(request.GroupBy))
            {
                throw new ArgumentException("groupBy is " + string.Join(", ", GroupKeys) + ".");
            }

            if (request.Measure != null && request.Measure != "length" && request.Measure != "area")
            {
                throw new ArgumentException("measure is length or area.");
            }

            if (
                request.Box != null
                && (request.Box.Count != 4 || request.Box.Any(v => double.IsNaN(v) || double.IsInfinity(v)))
            )
            {
                throw new ArgumentException("box is [minX, minY, maxX, maxY], four numbers.");
            }

            if (request.Match != null)
            {
                foreach (string key in request.Match)
                {
                    if (!SimilarKeys.Contains(key))
                    {
                        throw new ArgumentException("match is any of " + string.Join(", ", SimilarKeys) + ".");
                    }
                }
            }
        }

        /// <summary>Runs a request on the layout of a document.</summary>
        /// <param name="document">The drawing.</param>
        /// <param name="request">What to find.</param>
        /// <param name="mostGroups">The most groups the answer may hold, more refused; no limit where left out (the app's <c>find</c> sets <see cref="MostGroups"/>).</param>
        /// <returns>The count, the groups and the page, with the objects the document holds.</returns>
        /// <exception cref="ArgumentException">Thrown for a request that cannot be answered, or a layout or an entity the drawing has not.</exception>
        public static CadRemoteFindResult Find(
            CadDocument document,
            CadRemoteFindRequest request,
            int mostGroups = int.MaxValue
        )
        {
            Check(request);
            DxfEntity like = null;
            CadSpace space;

            if (request.Like != null)
            {
                like = document.FindEntity(request.Like);

                if (like == null || like.IsErased)
                {
                    throw new ArgumentException(
                        "The drawing " + document.Title + " has no object " + request.Like + "."
                    );
                }

                space = string.IsNullOrEmpty(request.Layout)
                    ? document.FindSpace(request.Like) ?? document.ModelSpace
                    : SpaceOf(document, request.Layout);
            }
            else
            {
                space = SpaceOf(document, request.Layout);
            }

            var items = new List<CadQueryItem>();

            foreach (DxfEntity entity in space.Block)
            {
                if (!entity.IsErased && !string.IsNullOrEmpty(entity.Handle))
                {
                    items.Add(new CadQueryItem(entity.Handle, entity));
                }
            }

            return Run(
                request,
                space.Name,
                items,
                () => LayerColors(document.Database),
                () => CadSpatial.Bounds(document, space),
                handles => CadSpatial.Bounds(document, handles),
                like,
                mostGroups
            );
        }

        /// <summary>
        /// Runs a request on the entities of a layout in the order it draws them. The boxes are asked of the functions only when a
        /// filter, the extents or the page needs them.
        /// </summary>
        /// <param name="request">What to find; checked by <see cref="Check"/> first.</param>
        /// <param name="layout">The name of the layout as it is given back.</param>
        /// <param name="items">The entities of the layout, none erased.</param>
        /// <param name="layerColors">The colour index of each layer by name, asked for when a colour is looked at.</param>
        /// <param name="spaceBoxes">The boxes of everything the layout draws.</param>
        /// <param name="boxesOf">The boxes of some handles.</param>
        /// <param name="like">The entity the rows must be like, where the request has <see cref="CadRemoteFindRequest.Like"/>.</param>
        /// <param name="mostGroups">The most groups the answer may hold, more refused; no limit where left out.</param>
        public static CadRemoteFindResult Run(
            CadRemoteFindRequest request,
            string layout,
            IReadOnlyList<CadQueryItem> items,
            Func<IReadOnlyDictionary<string, int>> layerColors,
            Func<CadBoundsTable> spaceBoxes,
            Func<IReadOnlyList<string>, CadBoundsTable> boxesOf,
            DxfEntity like,
            int mostGroups = int.MaxValue
        )
        {
            Check(request);
            string rows = request.Rows ?? "entities";
            HashSet<string> kinds = Names(request.Kinds, true);
            HashSet<string> layers = Names(request.Layers, false);
            HashSet<string> linetypes = Names(request.Linetypes, false);
            HashSet<int> colors =
                request.Colors == null || request.Colors.Count == 0 ? null : new HashSet<int>(request.Colors);
            HashSet<string> styles = Names(request.Styles, false);
            List<string> types = DimensionTypes(request.Types);
            var handles =
                request.Handles == null ? null : new HashSet<string>(request.Handles, StringComparer.OrdinalIgnoreCase);
            List<string> match =
                like == null
                    ? null
                    : (
                        request.Match == null || request.Match.Count == 0
                            ? new List<string> { "kind", "layer" }
                            : request.Match.Distinct().ToList()
                    );
            IReadOnlyDictionary<string, int> palette = null;
            string likeBlock = like is DxfBlockReference likeInsert ? CadDynamicBlocks.NameOf(likeInsert) : null;

            if (colors != null || request.GroupBy == "color" || (match != null && match.Contains("color")))
            {
                palette = layerColors();
            }

            HashSet<string> inside = request.Box == null ? null : HandlesInBox(spaceBoxes(), request.Box);
            bool grouped = request.GroupBy != null || request.Measure != null;
            var groups = new Dictionary<string, Tally>(StringComparer.Ordinal);
            var page = new List<(CadQueryItem Item, int Part)>();
            int total = 0;

            foreach (CadQueryItem item in items)
            {
                DxfEntity entity = item.Entity;

                if (
                    (kinds != null && !kinds.Contains(entity.DxfName))
                    || (rows != "texts" && layers != null && !layers.Contains(entity.Layer))
                    || (linetypes != null && !linetypes.Contains(entity.Linetype ?? "ByLayer"))
                    || (colors != null && !(EffectiveColor(entity, palette) is int index && colors.Contains(index)))
                    || (handles != null && !handles.Contains(item.Handle))
                    || (inside != null && !inside.Contains(item.Handle))
                    || (
                        request.Selectable
                        && entity is DxfViewport viewport
                        && (viewport.Number == 1 || (viewport.Number <= 0 && viewport.Id == 1))
                    )
                    || (like != null && !match.All(k => Same(k, like, entity, palette, likeBlock)))
                )
                {
                    continue;
                }

                if (rows == "dimensions" && !(entity is DxfDimension dimension && Wanted(dimension, types, styles)))
                {
                    continue;
                }

                int part = 0;
                string key = null;
                bool keyed = false;

                foreach (CadTextPart words in rows == "texts" ? TextParts(entity) : (IEnumerable<CadTextPart>)OnePart)
                {
                    int number = part++;

                    // The layer of a word is its own: an attribute of a block reference on Walls may be on Notes.
                    if (
                        rows == "texts"
                        && (
                            !Wanted(words, styles, request.Contains)
                            || (layers != null && !layers.Contains(words.Layer ?? string.Empty))
                        )
                    )
                    {
                        continue;
                    }

                    if (grouped && !keyed)
                    {
                        key = request.GroupBy == null ? "all" : GroupKey(request.GroupBy, entity, palette);
                        keyed = true;
                    }

                    if (total >= request.Skip && total < request.Skip + request.Take)
                    {
                        page.Add((item, number));
                    }

                    total++;

                    if (grouped && key != null)
                    {
                        if (!groups.TryGetValue(key, out Tally tally))
                        {
                            if (groups.Count >= mostGroups)
                            {
                                throw new ArgumentException(
                                    "The rows fall into more than 10 000 groups: narrow them with a filter, or group by something else."
                                );
                            }

                            groups[key] = tally = new Tally();
                        }

                        tally.Add(
                            request.Measure != null,
                            request.Measure == null ? null
                                : request.Measure == "length" ? CadEntityMeasure.Length(entity)
                                : CadEntityMeasure.Area(entity)
                        );
                    }
                }
            }

            var found = new List<CadRemoteFindRow>(page.Count);
            CadBoundsTable boxes = null;

            if (request.WithBoxes && page.Count > 0)
            {
                boxes = boxesOf(page.Select(p => p.Item.Handle).Distinct(StringComparer.OrdinalIgnoreCase).ToList());
            }

            Dictionary<string, double[]> byHandle = BoxesByHandle(boxes);

            foreach ((CadQueryItem item, int part) in page)
            {
                double[] box = null;

                if (byHandle != null)
                {
                    byHandle.TryGetValue(item.Handle, out box);
                }

                found.Add(new CadRemoteFindRow(item.Handle, part, item.Entity, box));
            }

            return new CadRemoteFindResult(
                total,
                layout,
                Ordered(groups),
                found,
                request.WithExtents ? Extents(spaceBoxes()) : null
            );
        }

        private static readonly CadTextPart[] OnePart = { null };

        private static List<CadRemoteFindGroup> Ordered(Dictionary<string, Tally> groups)
        {
            List<string> keys = groups.Keys.ToList();
            keys.Sort(KeyOrder);
            return keys.Select(k => groups[k].ToGroup(k)).ToList();
        }

        private static Dictionary<string, double[]> BoxesByHandle(CadBoundsTable boxes)
        {
            if (boxes == null)
            {
                return null;
            }

            var byHandle = new Dictionary<string, double[]>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < boxes.Handles.Length; i++)
            {
                byHandle[boxes.Handles[i]] = new[]
                {
                    boxes.Boxes[4 * i],
                    boxes.Boxes[4 * i + 1],
                    boxes.Boxes[4 * i + 2],
                    boxes.Boxes[4 * i + 3],
                };
            }

            return byHandle;
        }

        /// <summary>The box everything of a table of boxes takes; null for an empty table.</summary>
        private static double[] Extents(CadBoundsTable table)
        {
            if (table.Count == 0)
            {
                return null;
            }

            DisplayBox all = table.BoxOf(0);

            for (int i = 1; i < table.Count; i++)
            {
                all = all.Union(table.BoxOf(i));
            }

            return new[] { all.MinX, all.MinY, all.MaxX, all.MaxY };
        }

        /// <summary>Counts and adds up the rows of one group.</summary>
        private sealed class Tally
        {
            private int _count;
            private int _skipped;
            private double _sum;
            private double _min;
            private double _max;
            private bool _any;

            /// <summary>Counts a row; where the request measures, adds its measure to the sum, or counts it as skipped where it has none.</summary>
            public void Add(bool measuring, double? measure)
            {
                if (!measuring)
                {
                    _count++;
                    return;
                }

                if (!measure.HasValue)
                {
                    _skipped++;
                    return;
                }

                double value = measure.Value;
                _min = _any ? Math.Min(_min, value) : value;
                _max = _any ? Math.Max(_max, value) : value;
                _any = true;
                _sum += value;
                _count++;
            }

            public CadRemoteFindGroup ToGroup(string key) =>
                new CadRemoteFindGroup(key, _count, _skipped, _sum, _min, _max);
        }

        private static HashSet<string> Names(IReadOnlyList<string> names, bool upper) =>
            names == null || names.Count == 0
                ? null
                : new HashSet<string>(
                    names.Where(n => n != null).Select(n => upper ? n.Trim().ToUpperInvariant() : n.Trim()),
                    StringComparer.OrdinalIgnoreCase
                );

        /// <summary>The handles whose drawn box meets the box, grown by the tolerance.</summary>
        private static HashSet<string> HandlesInBox(CadBoundsTable rows, IReadOnlyList<double> box)
        {
            DisplayBox area = new DisplayBox(
                Math.Min(box[0], box[2]),
                Math.Min(box[1], box[3]),
                Math.Max(box[0], box[2]),
                Math.Max(box[1], box[3])
            ).Inflate(Tol.EqualPoint);
            var inside = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < rows.Count; i++)
            {
                if (area.Intersects(rows.BoxOf(i)))
                {
                    inside.Add(rows.Handles[i]);
                }
            }

            return inside;
        }

        /// <summary>The colour of each layer by name, as an entity by layer is drawn in it.</summary>
        public static Dictionary<string, int> LayerColors(DxfDatabase database)
        {
            var colors = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            foreach (DxfLayerTableRecord layer in database.LayerTable)
            {
                colors[layer.Name] = layer.ColorIndex;
            }

            return colors;
        }

        /// <summary>The colour index an entity is drawn in: its own, or its layer's where it is by layer; null for by block or a true colour.</summary>
        public static int? EffectiveColor(DxfEntity entity, IReadOnlyDictionary<string, int> layerColors)
        {
            if (entity.TrueColor.HasValue)
            {
                return null;
            }

            int index = entity.ColorIndex;

            if (index == 256)
            {
                return layerColors != null && layerColors.TryGetValue(entity.Layer, out int own) ? own : (int?)null;
            }

            return index == 0 ? (int?)null : index;
        }

        /// <summary>The colour as a group key: <c>7</c>, <c>BYBLOCK</c>, or <c>255,128,0</c> for a true colour.</summary>
        public static string ColorKey(DxfEntity entity, IReadOnlyDictionary<string, int> layerColors)
        {
            if (entity.TrueColor.HasValue)
            {
                int rgb = entity.TrueColor.Value;
                return string.Join(
                    ",",
                    ((rgb >> 16) & 255).ToString(CultureInfo.InvariantCulture),
                    ((rgb >> 8) & 255).ToString(CultureInfo.InvariantCulture),
                    (rgb & 255).ToString(CultureInfo.InvariantCulture)
                );
            }

            if (entity.ColorIndex == 0)
            {
                return "BYBLOCK";
            }

            int? index = EffectiveColor(entity, layerColors);
            return index.HasValue ? index.Value.ToString(CultureInfo.InvariantCulture) : "BYLAYER";
        }

        /// <summary>The key an entity is counted under; null for an entity with none (a block grouping leaves out what is no INSERT).</summary>
        public static string GroupKey(string groupBy, DxfEntity entity, IReadOnlyDictionary<string, int> layerColors)
        {
            switch (groupBy)
            {
                case "kind":
                    return entity.DxfName;
                case "layer":
                    return entity.Layer;
                case "block":
                    return entity is DxfBlockReference insert ? CadDynamicBlocks.NameOf(insert) : null;
                case "color":
                    return ColorKey(entity, layerColors);
                default:
                    return "all";
            }
        }

        /// <summary>Orders group keys: whole numbers (colour indexes) by value, the rest by text without regard to case, then by text.</summary>
        public static int KeyOrder(string a, string b)
        {
            bool aNumber = int.TryParse(a, NumberStyles.Integer, CultureInfo.InvariantCulture, out int x);
            bool bNumber = int.TryParse(b, NumberStyles.Integer, CultureInfo.InvariantCulture, out int y);

            if (aNumber && bNumber)
            {
                int byValue = x.CompareTo(y);
                return byValue != 0 ? byValue : string.CompareOrdinal(a, b);
            }

            if (aNumber != bNumber)
            {
                return aNumber ? -1 : 1;
            }

            int byCase = string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
            return byCase != 0 ? byCase : string.CompareOrdinal(a, b);
        }

        /// <summary>
        /// Whether two entities are the same in one property of <see cref="SimilarKeys"/>; <c>xBlock</c> is the name
        /// <see cref="CadDynamicBlocks.NameOf"/> gives <c>x</c> where it is a block reference, worked out once for the many
        /// entities it is compared with, and null for any other.
        /// </summary>
        public static bool Same(
            string key,
            DxfEntity x,
            DxfEntity y,
            IReadOnlyDictionary<string, int> layerColors,
            string xBlock
        )
        {
            switch (key)
            {
                case "kind":
                    return x.DxfName == y.DxfName;
                case "layer":
                    return string.Equals(x.Layer, y.Layer, StringComparison.OrdinalIgnoreCase);
                case "color":
                    return ColorKey(x, layerColors) == ColorKey(y, layerColors);
                case "linetype":
                    return string.Equals(
                        x.Linetype ?? "ByLayer",
                        y.Linetype ?? "ByLayer",
                        StringComparison.OrdinalIgnoreCase
                    );
                case "text_style":
                    return TextStyleOf(x) != null
                        && string.Equals(TextStyleOf(x), TextStyleOf(y), StringComparison.OrdinalIgnoreCase);
                default:
                    return xBlock != null
                        && y is DxfBlockReference q
                        && string.Equals(xBlock, CadDynamicBlocks.NameOf(q), StringComparison.OrdinalIgnoreCase);
            }
        }

        private static string TextStyleOf(DxfEntity entity) =>
            entity is DxfDBText text ? text.TextStyleName
            : entity is DxfMText mtext ? mtext.TextStyleName
            : null;

        /// <summary>The name of the kind of dimension, as <c>get_dimensions</c> gives it: <c>RotatedDimension</c>.</summary>
        public static string DimensionType(DxfDimension dimension) =>
            dimension.GetType().Name.Replace("Dxf", string.Empty);

        /// <summary>The names of the dimension types asked for, each with <c>Dimension</c> where it does not end so; null for none asked.</summary>
        private static List<string> DimensionTypes(IReadOnlyList<string> types) =>
            types == null || types.Count == 0
                ? null
                : types
                    .Where(t => t != null)
                    .Select(t =>
                        t.Trim().EndsWith("Dimension", StringComparison.OrdinalIgnoreCase)
                        || t.Trim().EndsWith("Dimension2", StringComparison.OrdinalIgnoreCase)
                        || t.Trim().EndsWith("DimensionLarge", StringComparison.OrdinalIgnoreCase)
                            ? t.Trim()
                            : t.Trim() + "Dimension"
                    )
                    .ToList();

        private static bool Wanted(DxfDimension dimension, List<string> types, HashSet<string> styles) =>
            (
                types == null
                || types.Any(t => DimensionType(dimension).StartsWith(t, StringComparison.OrdinalIgnoreCase))
            ) && (styles == null || styles.Contains(dimension.DimensionStyleName ?? string.Empty));

        private static bool Wanted(CadTextPart words, HashSet<string> styles, string contains) =>
            (styles == null || (words.Style != null && styles.Contains(words.Style)))
            && (
                string.IsNullOrEmpty(contains)
                || (words.Text ?? string.Empty).IndexOf(contains, StringComparison.OrdinalIgnoreCase) >= 0
            );

        /// <summary>
        /// The words of an entity, one row each: a TEXT, an MTEXT and a multileader with text content give one, a block reference one
        /// for each of its attributes that is not erased, the rest none.
        /// </summary>
        public static IEnumerable<CadTextPart> TextParts(DxfEntity entity)
        {
            switch (entity)
            {
                case DxfAttributeDefinition _:
                    yield break;
                case DxfDBText text:
                    yield return new CadTextPart
                    {
                        Kind = entity.DxfName,
                        Layer = entity.Layer,
                        Text = text.TextString,
                        X = text.Position.X,
                        Y = text.Position.Y,
                        Height = text.Height,
                        Rotation = text.Rotation,
                        Style = text.TextStyleName,
                    };
                    break;
                case DxfMText mtext:
                    yield return new CadTextPart
                    {
                        Kind = entity.DxfName,
                        Layer = entity.Layer,
                        Text = mtext.Text,
                        X = mtext.Location.X,
                        Y = mtext.Location.Y,
                        Height = mtext.TextHeight,
                        Rotation = mtext.Rotation,
                        Style = mtext.TextStyleName,
                    };
                    break;
                case DxfMLeader mleader
                    when mleader.ContentType == DxfContentType.MTextContent && mleader.MText != null:
                    yield return new CadTextPart
                    {
                        Kind = entity.DxfName,
                        Layer = entity.Layer,
                        Text = mleader.MText.Text,
                        X = mleader.TextLocation.X,
                        Y = mleader.TextLocation.Y,
                        Height = mleader.TextHeight,
                        Rotation = mleader.MText.Rotation,
                        Style = mleader.MText.TextStyleName,
                    };
                    break;
                case DxfBlockReference insert:
                    foreach (DxfAttributeReference attribute in insert.AttributeCollection.Where(a => !a.IsErased))
                    {
                        yield return new CadTextPart
                        {
                            Kind = "ATTRIB",

                            // An attribute on layer 0 is drawn on the layer of its block reference, as the objects of a block are.
                            Layer = string.Equals(attribute.Layer, "0", StringComparison.Ordinal)
                                ? entity.Layer
                                : attribute.Layer,
                            Text = attribute.TextString,
                            X = attribute.Position.X,
                            Y = attribute.Position.Y,
                            Height = attribute.Height,
                            Rotation = attribute.Rotation,
                            Style = attribute.TextStyleName,
                            Tag = attribute.Tag,
                        };
                    }

                    break;
            }
        }
    }
}
