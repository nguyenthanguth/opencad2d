using System;
using System.Collections.Generic;

namespace OpenCAD2D.Remote
{
    /// <summary>
    /// What <see cref="CadRemoteDocument.Find"/> asks the app: the entities of a layout that pass some filters, counted, grouped
    /// and read a page at a time, all done in the app so that only the page and the counts cross the pipe. A filter left null lets
    /// everything through. The rules are the ones the MCP server's query tools keep, which the file backend runs too.
    /// </summary>
    /// <example>
    /// <code>
    /// // How many lines and circles each layer of Sheet1 has, and the first five of them.
    /// var request = new CadRemoteFindRequest
    /// {
    ///     Layout = "Sheet1",
    ///     Kinds = new[] { "LINE", "CIRCLE" },
    ///     GroupBy = "layer",
    ///     Take = 5,
    ///     WithObjects = true,
    /// };
    /// </code>
    /// </example>
    public sealed class CadRemoteFindRequest
    {
        /// <summary>The most rows one request gives back, and so the most <see cref="Take"/> takes.</summary>
        public const int MostRows = 500;

        /// <summary>Gets or sets the layout to look in, <c>Model</c> or the name of a layout, compared without regard to case; null for model space (or, with <see cref="Like"/>, the layout the entity is in).</summary>
        public string Layout { get; set; }

        /// <summary>Gets or sets the DXF names of the kinds to keep, such as <c>LINE</c>, compared without regard to case; null for every kind.</summary>
        public IReadOnlyList<string> Kinds { get; set; }

        /// <summary>Gets or sets the names of the layers to keep, compared without regard to case; null for every layer.</summary>
        public IReadOnlyList<string> Layers { get; set; }

        /// <summary>Gets or sets the colour indexes to keep, the colour each entity is drawn in (a by-layer entity has its layer's); null for every colour.</summary>
        public IReadOnlyList<int> Colors { get; set; }

        /// <summary>Gets or sets the names of the linetypes to keep (<c>ByLayer</c> for an entity with none of its own), compared without regard to case; null for every linetype.</summary>
        public IReadOnlyList<string> Linetypes { get; set; }

        /// <summary>
        /// Gets or sets the box as <c>minX, minY, maxX, maxY</c>, four numbers in millimetres: keeps what is drawn inside or across it
        /// (the box each entity takes as drawn meets it, grown by a thousandth of a millimetre); null for no box.
        /// </summary>
        public IReadOnlyList<double> Box { get; set; }

        /// <summary>
        /// Gets or sets what a row is: <c>entities</c> (the default where null), <c>texts</c> (a row for each TEXT, MTEXT and
        /// multileader text, and for each attribute of a block reference) or <c>dimensions</c>.
        /// </summary>
        public string Rows { get; set; }

        /// <summary>Gets or sets, for <c>texts</c> and <c>dimensions</c>, the names of the text styles or dimension styles to keep, compared without regard to case; null for every style.</summary>
        public IReadOnlyList<string> Styles { get; set; }

        /// <summary>Gets or sets, for <c>texts</c>, a piece of text the words must hold, compared without regard to case; null or empty for every word.</summary>
        public string Contains { get; set; }

        /// <summary>Gets or sets, for <c>dimensions</c>, the types to keep, such as <c>Rotated</c> or <c>RadialDimension</c>, compared without regard to case; null for every type.</summary>
        public IReadOnlyList<string> Types { get; set; }

        /// <summary>
        /// Gets or sets the key the rows are counted by: <c>kind</c>, <c>layer</c>, <c>block</c> (the name of the block each
        /// INSERT places; the rest have none and are not counted) or <c>color</c> (the colour each is drawn in: an index,
        /// <c>BYBLOCK</c>, or red, green and blue); null for no groups (one group <c>all</c> where <see cref="Measure"/> is set).
        /// </summary>
        public string GroupBy { get; set; }

        /// <summary>Gets or sets what each group adds up, <c>length</c> in millimetres or <c>area</c> in square millimetres, or null for the counts alone.</summary>
        public string Measure { get; set; }

        /// <summary>Gets or sets the handles to look at: only these pass, in the order of the layout; null for all of the layout.</summary>
        public IReadOnlyList<string> Handles { get; set; }

        /// <summary>Gets or sets the handle of an entity the rows must be like; null for no such test. Where <see cref="Layout"/> is null the layout is the one that entity is in.</summary>
        public string Like { get; set; }

        /// <summary>Gets or sets what <see cref="Like"/> compares, any of <c>kind</c>, <c>layer</c>, <c>color</c>, <c>linetype</c>, <c>text_style</c>, <c>block</c>; null for kind and layer.</summary>
        public IReadOnlyList<string> Match { get; set; }

        /// <summary>Gets or sets whether the sheet's own viewport (number 1) is left out, as selecting everything leaves it.</summary>
        public bool Selectable { get; set; }

        /// <summary>Gets or sets how many rows to skip before the page: nought or more.</summary>
        public int Skip { get; set; }

        /// <summary>Gets or sets how many rows the page holds, from 0 (the counts alone, the default) to <see cref="MostRows"/>.</summary>
        public int Take { get; set; }

        /// <summary>Gets or sets whether the answer carries the objects of the page, as <see cref="CadRemoteDocument.GetObjectsByHandle"/> reads them (the blocks an INSERT places left out).</summary>
        public bool WithObjects { get; set; }

        /// <summary>Gets or sets whether the answer carries the box each row of the page takes as the app draws it.</summary>
        public bool WithBoxes { get; set; }

        /// <summary>Gets or sets whether the answer carries the box everything of the layout takes as drawn (the union of the boxes of all its entities, whatever the filters).</summary>
        public bool WithExtents { get; set; }

        internal static void Strings(JsonObject request, string name, IReadOnlyList<string> items)
        {
            if (items == null)
            {
                return;
            }

            var list = new JsonArray();

            foreach (string item in items)
            {
                list.Add(item ?? throw new ArgumentException("A name in " + name + " is null."));
            }

            request.Set(name, list);
        }

        /// <summary>Writes the members of the request the app reads.</summary>
        internal void Write(JsonObject request)
        {
            request.Set("layout", Layout).Set("rows", Rows).Set("contains", Contains);
            request.Set("groupBy", GroupBy).Set("measure", Measure).Set("like", Like);
            request.Set("skip", (long)Skip).Set("take", (long)Take);
            Strings(request, "kinds", Kinds);
            Strings(request, "layers", Layers);
            Strings(request, "linetypes", Linetypes);
            Strings(request, "styles", Styles);
            Strings(request, "types", Types);
            Strings(request, "handles", Handles);
            Strings(request, "match", Match);

            if (Colors != null)
            {
                var colors = new JsonArray();

                foreach (int color in Colors)
                {
                    colors.Add((long)color);
                }

                request.Set("colors", colors);
            }

            if (Box != null)
            {
                var box = new JsonArray();

                foreach (double value in Box)
                {
                    box.Add(value);
                }

                request.Set("box", box);
            }

            if (Selectable)
            {
                request.Set("selectable", true);
            }

            if (WithExtents)
            {
                request.Set("extents", true);
            }

            var with = new JsonArray();

            if (WithObjects)
            {
                with.Add("objects");
            }

            if (WithBoxes)
            {
                with.Add("boxes");
            }

            if (with.Count > 0)
            {
                request.Set("with", with);
            }
        }
    }
}
