using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>The kinds of edge of a <see cref="CadDrawingGraph"/>, numbered as <see cref="CadDrawingGraph.EdgeArray"/> gives them.</summary>
    public enum CadGraphEdgeKind
    {
        /// <summary>Two curves that come within the tolerance of each other: their ends meet, an end lies on the other, they cross, or they run along each other.</summary>
        Touches = 0,

        /// <summary>A closed boundary (a closed polyline, a circle, a whole ellipse, a closed spline) that holds the other entity inside it.</summary>
        Contains = 1,

        /// <summary>A dimension and what it measures: the objects its DIMASSOC ties it to, else the curves its definition points lie on.</summary>
        Dimensions = 2,

        /// <summary>A leader (or multileader) and what its arrow points at.</summary>
        Annotates = 3,
    }

    /// <summary>One edge of a <see cref="CadDrawingGraph"/>.</summary>
    public sealed class CadGraphEdge
    {
        internal CadGraphEdge(int source, int target, CadGraphEdgeKind kind, double x, double y)
        {
            Source = source;
            Target = target;
            Kind = kind;
            X = x;
            Y = y;
        }

        /// <summary>Gets the index of the node the edge leaves: the dimension, the leader, the boundary, the lower index of two that touch.</summary>
        public int Source { get; }

        /// <summary>Gets the index of the node the edge arrives at.</summary>
        public int Target { get; }

        /// <summary>Gets what the edge says.</summary>
        public CadGraphEdgeKind Kind { get; }

        /// <summary>Gets x of the place the two meet, in the drawing's own units; NaN for an edge of no one place (a boundary and what it holds).</summary>
        public double X { get; }

        /// <summary>Gets y of the place the two meet, in the drawing's own units; NaN for an edge of no one place.</summary>
        public double Y { get; }
    }

    /// <summary>
    /// A drawing as a graph for a network to read: a node for each entity of <see cref="CadFlatten"/> (numbered as
    /// <see cref="CadDrawingJson"/> lists them) and an edge for each way two entities are related: they touch, one holds the other,
    /// a dimension measures one, a leader points at one.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A drawing of 10 000 entities is worked with a grid over the boxes of the entities, so that only entities near each other
    /// are tested; the edges come out sorted by kind, source and target, whatever order the grid was walked in, so the same
    /// drawing gives the same graph. Relations are found within one layout, never between model space and a sheet.
    /// </para>
    /// <para>
    /// <b>touches</b>: two curves that come within the tolerance of each other: their ends meet, an end lies on the other, they
    /// cross, or they run along each other. Lines, arcs, circles and polylines (a bulge is an arc) are measured exactly, the
    /// nearest places of their sides and arcs; an ellipse or a spline by the library, an end of one within the tolerance of the
    /// other or a crossing of the two (to the library's 0.001 mm). <b>contains</b>: a closed curve whose outline (arcs and splines taken as 48 chords, a
    /// polyline's bulges as 12 per arc) holds the other entity: the four corners of its box inside or on the outline and the
    /// middle of the box inside it, with a box smaller than its own, so that a line along one side touches the boundary and is
    /// not held by it. <b>dimensions</b>: from a dimension to the entities of its DIMASSOC where it has one, else to the curves
    /// its definition points lie on. <b>annotates</b>: from a leader to the curves (and hatches) its arrow tip lies on.
    /// </para>
    /// </remarks>
    public sealed class CadDrawingGraph
    {
        private const int Chords = 48;
        private const int ArcChords = 12;

        private CadDrawingGraph(
            CadFlatDrawing flat,
            IReadOnlyList<CadGraphEdge> edges,
            double tolerance,
            bool truncated,
            int edgesFound
        )
        {
            Flat = flat;
            Edges = edges;
            Tolerance = tolerance;
            Truncated = truncated;
            EdgesFound = edgesFound;
        }

        /// <summary>Gets the walked drawing: its entities are the nodes, in this order.</summary>
        public CadFlatDrawing Flat { get; }

        /// <summary>Gets the number of nodes.</summary>
        public int NodeCount => Flat.Entities.Count;

        /// <summary>Gets the edges, sorted by kind, then source, then target.</summary>
        public IReadOnlyList<CadGraphEdge> Edges { get; }

        /// <summary>
        /// Gets whether the graph was cut at the cap it was built with: there are edges beyond those of <see cref="Edges"/>. The
        /// edges kept are the first of the whole graph in its order (kind, source, target), so the same drawing and cap give the
        /// same graph.
        /// </summary>
        public bool Truncated { get; }

        /// <summary>
        /// Gets how many edges had been found when the search stopped: the number of <see cref="Edges"/> for a graph that was not
        /// cut, and for one that was, at least one more than the cap (the search finishes the node it stops at, so the whole
        /// drawing has this many edges or more).
        /// </summary>
        public int EdgesFound { get; }

        /// <summary>Gets the tolerance in millimetres the touches were found to.</summary>
        public double Tolerance { get; }

        /// <summary>
        /// Gets the edges as numbers, for an array: <c>source, target, kind</c> of each edge in turn (kind as
        /// <see cref="CadGraphEdgeKind"/> numbers it), three numbers an edge. Taken as an array of shape (n, 3) of float64 by
        /// the Python package.
        /// </summary>
        public double[] EdgeArray()
        {
            var numbers = new double[Edges.Count * 3];

            for (int i = 0; i < Edges.Count; i++)
            {
                numbers[i * 3] = Edges[i].Source;
                numbers[i * 3 + 1] = Edges[i].Target;
                numbers[i * 3 + 2] = (int)Edges[i].Kind;
            }

            return numbers;
        }

        /// <summary>
        /// Writes the graph as JSON: <c>schema</c> <c>opencad2d.graph</c>, <c>version</c> 1, <c>tolerance</c>, <c>nodes</c> (each
        /// with its <c>id</c>, handle, kind, layer, colour, linetype, layout, box in millimetres, block path and words) and
        /// <c>edges</c> (<c>source</c>, <c>target</c>, <c>kind</c> as <c>touches</c>, <c>contains</c>, <c>dimensions</c> or
        /// <c>annotates</c>, and <c>at</c>, the place in millimetres or null), then <c>truncated</c> and <c>edgesFound</c>
        /// (<see cref="Truncated"/>, <see cref="EdgesFound"/>).
        /// </summary>
        /// <returns>The JSON text.</returns>
        public string ToJson()
        {
            var json = new CadJsonWriter(256 + NodeCount * 160 + Edges.Count * 60);
            json.Begin();
            json.Name("schema").Value("opencad2d.graph");
            json.Name("version").Value(1);
            json.Name("tolerance").Value(Tolerance);
            json.Name("nodes").BeginArray();

            for (int i = 0; i < NodeCount; i++)
            {
                CadFlatEntity flat = Flat.Entities[i];
                json.Begin();
                json.Name("id").Value(i);
                json.Name("handle").Value(flat.Handle);
                json.Name("kind").Value(flat.Entity.DxfName);
                json.Name("layer").Value(flat.Layer);
                json.Name("color").Value(CadDrawingJson.ColorText(flat.Color));
                json.Name("linetype").Value(flat.Linetype);
                json.Name("layout").Value(flat.Layout);
                double[] box = Flat.BoxOf(flat);

                if (box == null)
                {
                    json.Name("box").Null();
                }
                else
                {
                    json.Name("box").BeginArray().Value(box[0]).Value(box[1]).Value(box[2]).Value(box[3]).EndArray();
                }

                json.Name("path").BeginArray();

                foreach (string name in flat.Path)
                {
                    json.Value(name);
                }

                json.EndArray();
                json.Name("text").Value(WordsOf(flat.Entity));
                json.End();
            }

            json.EndArray();
            json.Name("edges").BeginArray();

            foreach (CadGraphEdge edge in Edges)
            {
                json.Begin();
                json.Name("source").Value(edge.Source);
                json.Name("target").Value(edge.Target);
                json.Name("kind").Value(KindName(edge.Kind));
                json.Name("at");

                if (double.IsNaN(edge.X))
                {
                    json.Null();
                }
                else
                {
                    json.Pair(edge.X * Flat.Entities[edge.Source].Scale, edge.Y * Flat.Entities[edge.Source].Scale);
                }

                json.End();
            }

            json.EndArray();
            json.Name("truncated").Value(Truncated);
            json.Name("edgesFound").Value(EdgesFound);
            json.End();
            return json.ToString();
        }

        /// <summary>The words an entity shows, or null for one that shows none.</summary>
        private static string WordsOf(DxfEntity entity)
        {
            try
            {
                switch (entity)
                {
                    case DxfAttributeReference attribute:
                        return attribute.IsMTextAttribute && attribute.MTextAttribute != null
                            ? attribute.MTextAttribute.Text
                            : attribute.TextString;
                    case DxfAttributeDefinition definition:
                        return definition.IsMTextAttributeDefinition && definition.MTextAttributeDefinition != null
                            ? definition.MTextAttributeDefinition.Text
                            : definition.TextString;
                    case DxfDBText text:
                        return text.TextString;
                    case DxfMText mtext:
                        return mtext.Text;
                    case DxfDimension dimension:
                        return dimension.DimensionText;
                    case DxfMLeader mleader:
                        return mleader.ContentType == DxfContentType.MTextContent && mleader.MText != null
                            ? mleader.MText.Text
                            : null;
                    default:
                        return null;
                }
            }
            catch (Exception exception)
                when (exception is InvalidOperationException
                    || exception is ArgumentException
                    || exception is NotSupportedException
                )
            {
                return null;
            }
        }

        /// <summary>The name an edge kind goes under in JSON.</summary>
        internal static string KindName(CadGraphEdgeKind kind) =>
            kind == CadGraphEdgeKind.Touches ? "touches"
            : kind == CadGraphEdgeKind.Contains ? "contains"
            : kind == CadGraphEdgeKind.Dimensions ? "dimensions"
            : "annotates";

        /// <summary>
        /// Builds the graph of a drawing: walks it (<see cref="CadFlatten.Walk"/>) and finds the edges.
        /// </summary>
        /// <param name="document">The drawing.</param>
        /// <param name="layout">The layout to take, or null for model space and every layout.</param>
        /// <param name="tolerance">How near two ends must be to touch, in millimetres: 0.001 is the library's own.</param>
        /// <returns>The graph.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the drawing is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the drawing has no layout of that name, or the tolerance is not a
        /// finite number above nought.</exception>
        public static CadDrawingGraph Build(CadDocument document, string layout, double tolerance) =>
            Build(CadFlatten.Walk(document, layout), tolerance, int.MaxValue);

        /// <summary>
        /// Builds the graph of a drawing, stopping when it has more than <paramref name="maxEdges"/> edges, so that a dense
        /// drawing (thousands of lines that cross each other) does not cost as many edges as it has crossings: the graph keeps
        /// the first <paramref name="maxEdges"/> edges of the whole one in its order (kind, source, target) and says so with
        /// <see cref="Truncated"/> and <see cref="EdgesFound"/>. A drawing of 600 lines across 600 others, whose 360 000 crossings
        /// are the touches, built with a cap of 50, keeps the 50 edges of its first line and has <c>EdgesFound</c> 600.
        /// </summary>
        /// <param name="document">The drawing.</param>
        /// <param name="layout">The layout to take, or null for model space and every layout.</param>
        /// <param name="tolerance">How near two ends must be to touch, in millimetres: 0.001 is the library's own.</param>
        /// <param name="maxEdges">The most edges to keep; above nought.</param>
        /// <returns>The graph.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the drawing is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the drawing has no layout of that name, the tolerance is not a
        /// finite number above nought, or the cap is not above nought.</exception>
        public static CadDrawingGraph Build(CadDocument document, string layout, double tolerance, int maxEdges) =>
            Build(CadFlatten.Walk(document, layout), tolerance, maxEdges);

        /// <summary>Builds the graph of a drawing already walked.</summary>
        /// <param name="flat">The walk.</param>
        /// <param name="tolerance">How near two ends must be to touch, in millimetres.</param>
        /// <returns>The graph.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the walk is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the tolerance is not a finite number above nought.</exception>
        public static CadDrawingGraph Build(CadFlatDrawing flat, double tolerance) =>
            Build(flat, tolerance, int.MaxValue);

        /// <summary>Builds the graph of a drawing already walked, with a cap on its edges (see <see cref="Build(CadDocument, string, double, int)"/>).</summary>
        /// <param name="flat">The walk.</param>
        /// <param name="tolerance">How near two ends must be to touch, in millimetres.</param>
        /// <param name="maxEdges">The most edges to keep; above nought.</param>
        /// <returns>The graph.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the walk is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the tolerance is not a finite number above nought, or the cap is not above nought.</exception>
        public static CadDrawingGraph Build(CadFlatDrawing flat, double tolerance, int maxEdges)
        {
            if (flat == null)
            {
                throw new ArgumentNullException(nameof(flat));
            }

            Guard.Argument(
                Guard.IsFinite(tolerance) && tolerance > 0.0,
                nameof(tolerance),
                "The tolerance is a number of millimetres above nought."
            );
            Guard.Argument(maxEdges > 0, nameof(maxEdges), "The cap is a number of edges above nought.");
            var edges = new Dictionary<long, CadGraphEdge>[4];

            for (int k = 0; k < edges.Length; k++)
            {
                edges[k] = new Dictionary<long, CadGraphEdge>(new KeyComparer());
            }

            var items = new Item[flat.Entities.Count];

            for (int i = 0; i < items.Length; i++)
            {
                items[i] = new Item(flat.Entities[i]);
            }

            // One layout at a time, in the order the walk gives them: a node of a sheet is never related to one of model space.
            var builderOf = new Builder[items.Length];

            foreach (
                IGrouping<string, int> group in Enumerable.Range(0, items.Length).GroupBy(i => flat.Entities[i].Layout)
            )
            {
                var layoutItems = group.ToList();
                double tolerance2 = tolerance / flat.Entities[layoutItems[0]].Scale;

                if (!Guard.IsFinite(tolerance2))
                {
                    tolerance2 = double.MaxValue;
                }

                var builder = new Builder(items, layoutItems, tolerance2, edges);
                builder.Fill();

                foreach (int i in layoutItems)
                {
                    builderOf[i] = builder;
                }
            }

            // Kind by kind and, within a kind, node by node in the order of the walk across the layouts: a node's row is every edge
            // it is the source of. So every edge not yet found comes after every edge found, in the order the edges are given
            // in, and a graph with more than the cap can stop at the end of a row holding the first of its edges.
            bool truncated = false;
            int found = 0;

            for (int kind = 0; kind < edges.Length && !truncated; kind++)
            {
                for (int i = 0; i < items.Length && !truncated; i++)
                {
                    builderOf[i].Row((CadGraphEdgeKind)kind, i);
                    found = edges[0].Count + edges[1].Count + edges[2].Count + edges[3].Count;
                    truncated = found > maxEdges;
                }
            }

            var sorted = new List<CadGraphEdge>();

            foreach (Dictionary<long, CadGraphEdge> ofKind in edges)
            {
                sorted.AddRange(ofKind.Values.OrderBy(e => e.Source).ThenBy(e => e.Target));
            }

            if (truncated)
            {
                sorted.RemoveRange(maxEdges, sorted.Count - maxEdges);
            }

            return new CadDrawingGraph(flat, sorted.AsReadOnly(), tolerance, truncated, found);
        }

        /// <summary>The key of an edge within its kind: the source as the high half of a long, the target as the low.</summary>
        private static long Key(int source, int target) => ((long)source << 32) | (uint)target;

        /// <summary>Compares the keys of edges as the numbers they are, multiplying them by a large odd number so that near numbers spread.</summary>
        private sealed class KeyComparer : IEqualityComparer<long>
        {
            public bool Equals(long x, long y) => x == y;

            public int GetHashCode(long key) => unchecked((int)(((ulong)key * 0x9E3779B97F4A7C15UL) >> 32));
        }

        /// <summary>What the graph keeps of a node: its box, and the curve and region it may be.</summary>
        private sealed class Item
        {
            public readonly CadFlatEntity Flat;
            public bool HasBox;
            public double MinX,
                MinY,
                MaxX,
                MaxY;
            public DxfCurve Curve;
            public CadPrimitive[] Prims;
            public GeoPoint2? Start,
                End;
            public List<GeoPoint2> Outline;
            private List<List<GeoPoint2>> _hatchLoops;
            private bool _hatchLoopsLoaded;

            public Item(CadFlatEntity flat)
            {
                Flat = flat;

                try
                {
                    GeoAabb3 box = CadSolids.ExtentsOf(flat.Entity);

                    if (
                        Guard.IsFinite(box.Min.X)
                        && Guard.IsFinite(box.Min.Y)
                        && Guard.IsFinite(box.Max.X)
                        && Guard.IsFinite(box.Max.Y)
                        && box.Min.X <= box.Max.X
                        && box.Min.Y <= box.Max.Y
                    )
                    {
                        HasBox = true;
                        MinX = box.Min.X;
                        MinY = box.Min.Y;
                        MaxX = box.Max.X;
                        MaxY = box.Max.Y;
                    }
                }
                catch (Exception exception)
                    when (exception is InvalidOperationException
                        || exception is ArgumentException
                        || exception is NotSupportedException
                    )
                {
                    // An entity with no extents is a node, and has no place.
                }

                if (
                    flat.Entity is DxfCurve curve
                    && !(curve is DxfLeader)
                    && !(curve is DxfRay)
                    && !(curve is DxfXline)
                    && HasBox
                )
                {
                    Curve = curve;

                    try
                    {
                        if (!curve.Closed)
                        {
                            GeoPoint3 start = curve.StartPoint;
                            GeoPoint3 end = curve.EndPoint;
                            Start = new GeoPoint2(start.X, start.Y);
                            End = new GeoPoint2(end.X, end.Y);
                        }

                        Outline = OutlineOf(curve);
                        Prims = CadPrimitive.Of(curve)?.ToArray();
                    }
                    catch (Exception exception)
                        when (exception is InvalidOperationException
                            || exception is ArgumentException
                            || exception is NotSupportedException
                        )
                    {
                        Curve = null;
                    }
                }
            }

            public List<List<GeoPoint2>> GetHatchLoops(DxfHatch hatch)
            {
                if (!_hatchLoopsLoaded)
                {
                    _hatchLoopsLoaded = true;

                    try
                    {
                        _hatchLoops = LoopsOf(hatch);
                    }
                    catch (Exception exception)
                        when (exception is InvalidOperationException
                            || exception is ArgumentException
                            || exception is NotSupportedException
                        )
                    {
                        _hatchLoops = null;
                    }
                }

                return _hatchLoops;
            }

            public double Area
            {
                get
                {
                    double w = MaxX - MinX;
                    double h = MaxY - MinY;

                    if (w <= 0.0 || h <= 0.0)
                    {
                        return 0.0;
                    }

                    double area = w * h;
                    return Guard.IsFinite(area) ? area : double.PositiveInfinity;
                }
            }
        }

        private static List<List<GeoPoint2>> LoopsOf(DxfHatch hatch)
        {
            var loops = new List<List<GeoPoint2>>();

            for (int i = 0; i < hatch.NumberOfLoops; i++)
            {
                DxfHatchLoop loop = hatch.GetLoopAt(i);
                var ring = new List<GeoPoint2>();

                if (loop.Polyline is GeoPolygonArc3 polygon)
                {
                    AppendArcChain(ring, polygon.Vertices, polygon.Bulges, polygon.Normals, true);
                }
                else if (loop.Polyline is GeoPolylineArc3 polyline)
                {
                    AppendArcChain(ring, polyline.Vertices, polyline.Bulges, polyline.Normals, false);
                }
                else
                {
                    foreach (object curve in loop.Curves)
                    {
                        switch (curve)
                        {
                            case GeoLine3 line:
                                ring.Add(new GeoPoint2(line.StartPoint.X, line.StartPoint.Y));
                                break;
                            case GeoEdge3 edge:
                                ring.Add(new GeoPoint2(edge.StartPoint.X, edge.StartPoint.Y));
                                break;
                            case GeoArc3 arc:
                                for (int k = 0; k < ArcChords; k++)
                                {
                                    GeoPoint3 p = arc.GetPointAtParameter((double)k / ArcChords);
                                    ring.Add(new GeoPoint2(p.X, p.Y));
                                }

                                break;
                            case GeoCircle3 circle:
                                for (int k = 0; k < Chords; k++)
                                {
                                    GeoPoint3 p = circle.GetPointAtParameter((double)k / Chords);
                                    ring.Add(new GeoPoint2(p.X, p.Y));
                                }

                                break;
                            case GeoEllipse3 ellipse:
                                for (int k = 0; k < Chords; k++)
                                {
                                    GeoPoint3 p = ellipse.GetPointAtAngle(2.0 * Math.PI * k / Chords);
                                    ring.Add(new GeoPoint2(p.X, p.Y));
                                }

                                break;
                            case GeoSpline3 spline:
                                for (int k = 0; k < 24; k++)
                                {
                                    GeoPoint3 p = spline.GetPointAtParameter(k / 24.0);
                                    ring.Add(new GeoPoint2(p.X, p.Y));
                                }

                                break;
                        }
                    }
                }

                if (ring.Count >= 3)
                {
                    loops.Add(ring);
                }
            }

            return loops.Count > 0 ? loops : null;
        }

        private static void AppendArcChain(
            List<GeoPoint2> ring,
            IReadOnlyList<GeoPoint3> vertices,
            IReadOnlyList<double> bulges,
            IReadOnlyList<GeoVector3> normals,
            bool closed
        )
        {
            int count = vertices.Count;

            for (int i = 0; i < count; i++)
            {
                GeoPoint3 from = vertices[i];
                ring.Add(new GeoPoint2(from.X, from.Y));

                if (!closed && i == count - 1)
                {
                    continue;
                }

                double bulge = i < bulges.Count ? bulges[i] : 0.0;

                if (normals != null && i < normals.Count && normals[i].Z < 0.0)
                {
                    bulge = -bulge;
                }

                GeoPoint3 to = vertices[(i + 1) % count];
                CadPrimitive.AppendBulgeChords(ring, from.X, from.Y, to.X, to.Y, bulge, ArcChords);
            }
        }

        /// <summary>The outline of a closed curve as chords, or null for one that is open or has none to be inside of.</summary>
        private static List<GeoPoint2> OutlineOf(DxfCurve curve)
        {
            if (!curve.Closed)
            {
                return null;
            }

            var outline = new List<GeoPoint2>();

            if (curve is DxfPolyline polyline)
            {
                // The corners of a closed polyline, each bulge sampled as the arc it draws.
                int count = polyline.NumberOfVertices;
                bool flip = polyline.Normal.Z < 0.0;

                for (int i = 0; i < count; i++)
                {
                    GeoPoint3 from = polyline.GetPoint3dAt(i);
                    outline.Add(new GeoPoint2(from.X, from.Y));
                    double bulge = flip ? -polyline.GetBulgeAt(i) : polyline.GetBulgeAt(i);
                    GeoPoint3 to = polyline.GetPoint3dAt((i + 1) % count);
                    CadPrimitive.AppendBulgeChords(outline, from.X, from.Y, to.X, to.Y, bulge, ArcChords);
                }

                return outline.Count >= 3 ? outline : null;
            }

            if (curve is DxfPolyline2d poly2d && poly2d.PolyType == DxfPoly2dType.SimplePoly)
            {
                bool flip = poly2d.Normal.Z < 0.0;
                var vertices = new List<DxfVertex2d>();

                foreach (DxfVertex2d vertex in poly2d)
                {
                    if (vertex.VertexType != DxfVertex2dType.SplineControlVertex)
                    {
                        vertices.Add(vertex);
                    }
                }

                int count = vertices.Count;

                for (int i = 0; i < count; i++)
                {
                    GeoPoint3 from = poly2d.VertexPosition(vertices[i]);
                    outline.Add(new GeoPoint2(from.X, from.Y));
                    double bulge = flip ? -vertices[i].Bulge : vertices[i].Bulge;
                    GeoPoint3 to = poly2d.VertexPosition(vertices[(i + 1) % count]);
                    CadPrimitive.AppendBulgeChords(outline, from.X, from.Y, to.X, to.Y, bulge, ArcChords);
                }

                return outline.Count >= 3 ? outline : null;
            }

            if (curve is DxfPolyline3d poly3d && poly3d.PolyType == DxfPoly3dType.SimplePoly)
            {
                foreach (DxfPolylineVertex3d vertex in poly3d)
                {
                    if (vertex.VertexType != DxfVertex3dType.ControlVertex)
                    {
                        outline.Add(new GeoPoint2(vertex.Position.X, vertex.Position.Y));
                    }
                }

                return outline.Count >= 3 ? outline : null;
            }

            double start = curve.StartParam;
            double end = curve.EndParam;

            for (int i = 0; i < Chords; i++)
            {
                GeoPoint3 point = curve.GetPointAtParameter(start + (end - start) * i / Chords);
                outline.Add(new GeoPoint2(point.X, point.Y));
            }

            return outline;
        }

        private sealed class Builder
        {
            private readonly Item[] _items;
            private readonly List<int> _members;
            private readonly double _tolerance;
            private readonly Dictionary<long, CadGraphEdge>[] _edges;
            private readonly Dictionary<long, List<int>> _cells = new Dictionary<long, List<int>>(new KeyComparer());
            private readonly List<int> _large = new List<int>();
            private readonly HashSet<int> _seen = new HashSet<int>();
            private Dictionary<string, List<int>> _byHandle;
            private double _cell;

            public Builder(Item[] items, List<int> members, double tolerance, Dictionary<long, CadGraphEdge>[] edges)
            {
                _items = items;
                _members = members;
                _tolerance = tolerance;
                _edges = edges;
            }

            /// <summary>Finds the edges of one kind that node <paramref name="i"/> is the source of.</summary>
            public void Row(CadGraphEdgeKind kind, int i)
            {
                switch (kind)
                {
                    case CadGraphEdgeKind.Touches:
                        Touches(i);
                        break;
                    case CadGraphEdgeKind.Contains:
                        Contains(i);
                        break;
                    case CadGraphEdgeKind.Dimensions:
                        Dimensions(i);
                        break;
                    default:
                        Annotations(i);
                        break;
                }
            }

            // ---- the grid ------------------------------------------------------------------------------------------

            private static long CellKey(int x, int y) => ((long)x << 32) | (uint)y;

            private static bool TooManyCells(int x0, int x1, int y0, int y1)
            {
                long dx = (long)x1 - x0 + 1L;
                long dy = (long)y1 - y0 + 1L;
                return dx > 1024L || dy > 1024L || dx * dy > 1024L;
            }

            private int CellOf(double v) =>
                (int)Math.Max(Math.Min(Math.Floor(v / _cell), int.MaxValue / 2), int.MinValue / 2);

            /// <summary>Puts every node with a box in the cells it covers; one covering more than 32 by 32 cells goes in a list of its own.</summary>
            public void Fill()
            {
                var sizes = new List<double>();
                double minX = double.MaxValue,
                    minY = double.MaxValue,
                    maxX = double.MinValue,
                    maxY = double.MinValue;

                foreach (int i in _members)
                {
                    Item item = _items[i];

                    if (!item.HasBox)
                    {
                        continue;
                    }

                    double size = Math.Max(item.MaxX - item.MinX, item.MaxY - item.MinY);

                    if (size > 0.0 && Guard.IsFinite(size))
                    {
                        sizes.Add(size);
                    }

                    minX = Math.Min(minX, item.MinX);
                    minY = Math.Min(minY, item.MinY);
                    maxX = Math.Max(maxX, item.MaxX);
                    maxY = Math.Max(maxY, item.MaxY);
                }

                if (minX > maxX)
                {
                    _cell = 1.0;
                    return;
                }

                sizes.Sort();
                double median = sizes.Count == 0 ? 1.0 : sizes[sizes.Count / 2];
                double medianStep = Guard.IsFinite(median * 4.0) ? median * 4.0 : median;
                double extentStep = Math.Max(maxX / 1024.0 - minX / 1024.0, maxY / 1024.0 - minY / 1024.0);
                double tolStep = Guard.IsFinite(_tolerance * 8.0) ? _tolerance * 8.0 : _tolerance;
                _cell = Math.Max(Math.Max(medianStep, extentStep), tolStep);

                if (!(_cell > 0.0) || !Guard.IsFinite(_cell))
                {
                    _cell = 1.0;
                }

                foreach (int i in _members)
                {
                    Item item = _items[i];

                    if (!item.HasBox)
                    {
                        continue;
                    }

                    int x0 = CellOf(item.MinX - _tolerance),
                        x1 = CellOf(item.MaxX + _tolerance);
                    int y0 = CellOf(item.MinY - _tolerance),
                        y1 = CellOf(item.MaxY + _tolerance);

                    if (TooManyCells(x0, x1, y0, y1))
                    {
                        _large.Add(i);
                        continue;
                    }

                    for (int x = x0; x <= x1; x++)
                    {
                        for (int y = y0; y <= y1; y++)
                        {
                            long key = CellKey(x, y);

                            if (!_cells.TryGetValue(key, out List<int> list))
                            {
                                list = new List<int>(4);
                                _cells.Add(key, list);
                            }

                            list.Add(i);
                        }
                    }
                }
            }

            /// <summary>The nodes whose boxes may meet a box grown by the tolerance, each once, by index.</summary>
            private IEnumerable<int> Near(double minX, double minY, double maxX, double maxY, HashSet<int> seen)
            {
                seen.Clear();
                int x0 = CellOf(minX - _tolerance),
                    x1 = CellOf(maxX + _tolerance);
                int y0 = CellOf(minY - _tolerance),
                    y1 = CellOf(maxY + _tolerance);

                if (!TooManyCells(x0, x1, y0, y1))
                {
                    for (int x = x0; x <= x1; x++)
                    {
                        for (int y = y0; y <= y1; y++)
                        {
                            if (_cells.TryGetValue(CellKey(x, y), out List<int> list))
                            {
                                foreach (int j in list)
                                {
                                    if (seen.Add(j))
                                    {
                                        yield return j;
                                    }
                                }
                            }
                        }
                    }
                }
                else
                {
                    // A box of more than 1024 cells meets the nodes of the cells that exist, not each cell it covers.
                    foreach (KeyValuePair<long, List<int>> pair in _cells)
                    {
                        foreach (int j in pair.Value)
                        {
                            if (seen.Add(j))
                            {
                                yield return j;
                            }
                        }
                    }
                }

                foreach (int j in _large)
                {
                    if (seen.Add(j))
                    {
                        yield return j;
                    }
                }
            }

            private bool BoxesMeet(Item a, Item b, double grow) =>
                a.HasBox
                && b.HasBox
                && a.MinX <= b.MaxX + grow
                && b.MinX <= a.MaxX + grow
                && a.MinY <= b.MaxY + grow
                && b.MinY <= a.MaxY + grow;

            private void Add(CadGraphEdgeKind kind, int source, int target, double x, double y)
            {
                Dictionary<long, CadGraphEdge> ofKind = _edges[(int)kind];
                long key = Key(source, target);

                if (!ofKind.ContainsKey(key))
                {
                    ofKind.Add(key, new CadGraphEdge(source, target, kind, x, y));
                }
            }

            // ---- touches -------------------------------------------------------------------------------------------

            private void Touches(int i)
            {
                Item a = _items[i];

                if (a.Curve == null)
                {
                    return;
                }

                foreach (int j in Near(a.MinX, a.MinY, a.MaxX, a.MaxY, _seen))
                {
                    Item b = _items[j];

                    if (j <= i || b.Curve == null || !BoxesMeet(a, b, _tolerance))
                    {
                        continue;
                    }

                    if (Meet(a, b, out double x, out double y))
                    {
                        Add(CadGraphEdgeKind.Touches, i, j, x, y);
                    }
                }
            }

            private static double Distance(GeoPoint2 p, GeoPoint2 q) =>
                Math.Sqrt((p.X - q.X) * (p.X - q.X) + (p.Y - q.Y) * (p.Y - q.Y));

            /// <summary>Whether two curves meet, and where: ends together, an end on the other, or a crossing.</summary>
            private bool Meet(Item a, Item b, out double x, out double y)
            {
                x = y = 0.0;

                // Curves made of sides and arcs are measured here, exactly; the rest (splines, ellipses) by the library.
                if (a.Prims != null && b.Prims != null)
                {
                    return MeetPrimitives(a.Prims, b.Prims, out x, out y);
                }
                GeoPoint2?[] ends = { a.Start, a.End };
                GeoPoint2?[] others = { b.Start, b.End };

                foreach (GeoPoint2? p in ends)
                {
                    foreach (GeoPoint2? q in others)
                    {
                        if (p.HasValue && q.HasValue && Distance(p.Value, q.Value) <= _tolerance)
                        {
                            x = (p.Value.X + q.Value.X) / 2.0;
                            y = (p.Value.Y + q.Value.Y) / 2.0;
                            return true;
                        }
                    }
                }

                foreach (GeoPoint2? p in ends)
                {
                    if (p.HasValue && OnCurve(b.Curve, p.Value, out x, out y))
                    {
                        return true;
                    }
                }

                foreach (GeoPoint2? q in others)
                {
                    if (q.HasValue && OnCurve(a.Curve, q.Value, out x, out y))
                    {
                        return true;
                    }
                }

                try
                {
                    IReadOnlyList<GeoPoint3> points = a.Curve.IntersectWith(b.Curve, DxfIntersect.OnBothOperands);

                    foreach (GeoPoint3 pt in points)
                    {
                        if (!Guard.IsFinite(pt.X) || !Guard.IsFinite(pt.Y))
                        {
                            continue;
                        }

                        GeoPoint3 onA = a.Curve.GetClosestPointTo(pt, false);
                        GeoPoint3 onB = b.Curve.GetClosestPointTo(pt, false);

                        if (Distance(new GeoPoint2(onA.X, onA.Y), new GeoPoint2(onB.X, onB.Y)) <= _tolerance)
                        {
                            x = pt.X;
                            y = pt.Y;
                            return true;
                        }
                    }
                }
                catch (Exception exception)
                    when (exception is InvalidOperationException
                        || exception is ArgumentException
                        || exception is NotSupportedException
                    )
                {
                    // A pair the library has no intersection of does not cross.
                }

                return false;
            }

            /// <summary>
            /// Whether two curves made of sides and arcs come within the tolerance of each other (they cross, meet or lie along each
            /// other), and where: the first pair of parts, in the order of the curves, that do.
            /// </summary>
            private bool MeetPrimitives(CadPrimitive[] first, CadPrimitive[] second, out double x, out double y)
            {
                for (int i = 0; i < first.Length; i++)
                {
                    for (int j = 0; j < second.Length; j++)
                    {
                        if (
                            first[i].MinX > second[j].MaxX + _tolerance
                            || second[j].MinX > first[i].MaxX + _tolerance
                            || first[i].MinY > second[j].MaxY + _tolerance
                            || second[j].MinY > first[i].MaxY + _tolerance
                        )
                        {
                            continue;
                        }

                        if (CadPrimitive.Distance(first[i], second[j], out x, out y) <= _tolerance)
                        {
                            return true;
                        }
                    }
                }

                x = y = 0.0;
                return false;
            }

            /// <summary>Whether a point is within the tolerance of a curve, and the nearest place on it.</summary>
            private bool OnCurve(DxfCurve curve, GeoPoint2 point, out double x, out double y)
            {
                x = y = 0.0;

                try
                {
                    GeoPoint3 near = curve.GetClosestPointTo(new GeoPoint3(point.X, point.Y, 0.0), false);

                    if (Distance(new GeoPoint2(near.X, near.Y), point) <= _tolerance)
                    {
                        x = near.X;
                        y = near.Y;
                        return true;
                    }
                }
                catch (Exception exception)
                    when (exception is InvalidOperationException
                        || exception is ArgumentException
                        || exception is NotSupportedException
                    )
                {
                    // A curve with nothing near has nothing to be on.
                }

                return false;
            }

            // ---- contains ------------------------------------------------------------------------------------------

            /// <summary>Whether a point is inside an outline; one on it, to within the tolerance, is inside unless strict is asked for.</summary>
            private bool Inside(List<GeoPoint2> outline, double x, double y, bool strict)
            {
                bool inside = false;

                for (int i = 0, j = outline.Count - 1; i < outline.Count; j = i++)
                {
                    GeoPoint2 p = outline[i];
                    GeoPoint2 q = outline[j];

                    if (DistanceToSegment(x, y, p, q) <= _tolerance)
                    {
                        return !strict;
                    }

                    if ((p.Y > y) != (q.Y > y) && x < (q.X - p.X) * (y - p.Y) / (q.Y - p.Y) + p.X)
                    {
                        inside = !inside;
                    }
                }

                return inside;
            }

            private static double DistanceToSegment(double x, double y, GeoPoint2 p, GeoPoint2 q) =>
                CadPrimitive.DistanceToSegment(x, y, p.X, p.Y, q.X, q.Y);

            private void Contains(int i)
            {
                Item region = _items[i];

                if (region.Outline == null)
                {
                    return;
                }

                foreach (int j in Near(region.MinX, region.MinY, region.MaxX, region.MaxY, _seen))
                {
                    Item inner = _items[j];

                    if (
                        j == i
                        || !inner.HasBox
                        || inner.MinX < region.MinX - _tolerance
                        || inner.MinY < region.MinY - _tolerance
                        || inner.MaxX > region.MaxX + _tolerance
                        || inner.MaxY > region.MaxY + _tolerance
                        || inner.Area >= region.Area - _tolerance * _tolerance
                    )
                    {
                        continue;
                    }

                    if (
                        Inside(region.Outline, inner.MinX, inner.MinY, false)
                        && Inside(region.Outline, inner.MaxX, inner.MinY, false)
                        && Inside(region.Outline, inner.MaxX, inner.MaxY, false)
                        && Inside(region.Outline, inner.MinX, inner.MaxY, false)
                        && Inside(
                            region.Outline,
                            (inner.MinX + inner.MaxX) / 2.0,
                            (inner.MinY + inner.MaxY) / 2.0,
                            true
                        )
                    )
                    {
                        Add(CadGraphEdgeKind.Contains, i, j, double.NaN, double.NaN);
                    }
                }
            }

            // ---- dimensions ----------------------------------------------------------------------------------------

            /// <summary>The points of a dimension that lie on what it measures.</summary>
            private static IEnumerable<GeoPoint3> MeasuredPoints(DxfDimension dimension)
            {
                switch (dimension)
                {
                    case DxfRotatedDimension rotated:
                        return new[] { rotated.XLine1Point, rotated.XLine2Point };
                    case DxfAlignedDimension aligned:
                        return new[] { aligned.XLine1Point, aligned.XLine2Point };
                    case DxfRadialDimension radial:
                        return new[] { radial.ChordPoint };
                    case DxfDiametricDimension diameter:
                        return new[] { diameter.ChordPoint, diameter.FarChordPoint };
                    case DxfOrdinateDimension ordinate:
                        return new[] { ordinate.DefiningPoint };
                    case DxfLineAngularDimension2 angular2:
                        return new[]
                        {
                            angular2.XLine1Start,
                            angular2.XLine1End,
                            angular2.XLine2Start,
                            angular2.XLine2End,
                        };
                    case DxfPoint3AngularDimension angular3:
                        return new[] { angular3.XLine1Point, angular3.XLine2Point };
                    case DxfArcDimension arcLength:
                        return new[] { arcLength.XLine1Point, arcLength.XLine2Point };
                    case DxfRadialDimensionLarge jogged:
                        return new[] { jogged.ChordPoint };
                    default:
                        return new GeoPoint3[0];
                }
            }

            /// <summary>The nodes of the layout by handle (a block reference's pieces share one), made on the first dimension.</summary>
            private Dictionary<string, List<int>> ByHandle()
            {
                if (_byHandle == null)
                {
                    _byHandle = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);

                    foreach (int i in _members)
                    {
                        string handle = _items[i].Flat.Handle;

                        if (!_byHandle.TryGetValue(handle ?? string.Empty, out List<int> list))
                        {
                            list = new List<int>(1);
                            _byHandle.Add(handle ?? string.Empty, list);
                        }

                        list.Add(i);
                    }
                }

                return _byHandle;
            }

            private void Dimensions(int i)
            {
                if (!(_items[i].Flat.Entity is DxfDimension dimension))
                {
                    return;
                }

                bool tied = false;

                try
                {
                    DxfDimAssoc assoc = dimension.DimAssoc;

                    if (assoc != null)
                    {
                        foreach (DxfOsnapPointRef reference in assoc.PointReferences)
                        {
                            if (
                                reference.ObjectHandle != null
                                && ByHandle().TryGetValue(reference.ObjectHandle, out List<int> targets)
                            )
                            {
                                foreach (int target in targets.Where(t => t != i))
                                {
                                    Add(CadGraphEdgeKind.Dimensions, i, target, reference.Point.X, reference.Point.Y);
                                    tied = true;
                                }
                            }
                        }
                    }
                }
                catch (Exception exception)
                    when (exception is InvalidOperationException
                        || exception is ArgumentException
                        || exception is NotSupportedException
                    )
                {
                    // A dimension whose association cannot be read is taken by its points.
                }

                if (tied)
                {
                    return;
                }

                foreach (GeoPoint3 point in MeasuredPoints(dimension))
                {
                    foreach (int j in CurvesAt(point.X, point.Y, _seen, i))
                    {
                        Add(CadGraphEdgeKind.Dimensions, i, j, point.X, point.Y);
                    }
                }
            }

            /// <summary>The curve nodes within the tolerance of a point, other than the one that asks, in index order.</summary>
            private List<int> CurvesAt(double x, double y, HashSet<int> seen, int except)
            {
                var found = new List<int>();

                foreach (int j in Near(x, y, x, y, seen))
                {
                    Item item = _items[j];

                    if (j != except && item.Curve != null && OnCurve(item.Curve, new GeoPoint2(x, y), out _, out _))
                    {
                        found.Add(j);
                    }
                }

                found.Sort();
                return found;
            }

            // ---- annotates -----------------------------------------------------------------------------------------

            private void Annotations(int i)
            {
                DxfEntity entity = _items[i].Flat.Entity;
                var tips = new List<GeoPoint3>();

                try
                {
                    if (entity is DxfLeader leader && leader.HasArrowHead && leader.NumVertices > 0)
                    {
                        tips.Add(leader.FirstVertex);
                    }
                    else if (entity is DxfMLeader mleader)
                    {
                        foreach (int leaderIndex in mleader.GetLeaderIndexes())
                        {
                            foreach (int lineIndex in mleader.GetLeaderLineIndexes(leaderIndex))
                            {
                                if (mleader.VerticesCount(lineIndex) > 0)
                                {
                                    tips.Add(mleader.GetVertex(lineIndex, 0));
                                }
                            }
                        }
                    }
                }
                catch (Exception exception)
                    when (exception is InvalidOperationException
                        || exception is ArgumentException
                        || exception is NotSupportedException
                    )
                {
                    return;
                }

                foreach (GeoPoint3 tip in tips)
                {
                    foreach (int j in Near(tip.X, tip.Y, tip.X, tip.Y, _seen).ToList().OrderBy(k => k))
                    {
                        Item item = _items[j];
                        bool onIt =
                            j != i
                            && (
                                item.Curve != null && OnCurve(item.Curve, new GeoPoint2(tip.X, tip.Y), out _, out _)
                                || item.Flat.Entity is DxfHatch hatch
                                    && item.HasBox
                                    && OnHatch(item, hatch, tip.X, tip.Y)
                            );

                        if (onIt)
                        {
                            Add(CadGraphEdgeKind.Annotates, i, j, tip.X, tip.Y);
                        }
                    }
                }
            }

            private bool OnHatch(Item item, DxfHatch hatch, double x, double y)
            {
                if (!Within(item, x, y))
                {
                    return false;
                }

                List<List<GeoPoint2>> loops = item.GetHatchLoops(hatch);

                if (loops == null)
                {
                    return true;
                }

                int insideCount = 0;

                foreach (List<GeoPoint2> loop in loops)
                {
                    for (int k = 0, prev = loop.Count - 1; k < loop.Count; prev = k++)
                    {
                        if (DistanceToSegment(x, y, loop[k], loop[prev]) <= _tolerance)
                        {
                            return true;
                        }
                    }

                    if (Inside(loop, x, y, true))
                    {
                        insideCount++;
                    }
                }

                switch (hatch.HatchStyle)
                {
                    case DxfHatchStyle.Ignore:
                        return insideCount > 0;
                    case DxfHatchStyle.Outer:
                        return insideCount == 1;
                    default:
                        return (insideCount & 1) == 1;
                }
            }

            private bool Within(Item item, double x, double y) =>
                x >= item.MinX - _tolerance
                && x <= item.MaxX + _tolerance
                && y >= item.MinY - _tolerance
                && y <= item.MaxY + _tolerance;
        }
    }
}
