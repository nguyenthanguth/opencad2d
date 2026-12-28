using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    public static partial class CadBoundaryFinder
    {
        /// <summary>
        /// The objects of a space gathered for the areas round points, as the search for one point takes them. Made for one point
        /// it is that search. Made to be reused (<see cref="ForPoints"/>) it keeps the graph of the drawing it traces for one
        /// point and finds the next point in it, so that a cursor moving over open space (the hatch preview) builds the graph
        /// once instead of on every move. It finds what the search for one point finds, in a drawing that stays as it was, within
        /// a view that stays as it was, and with the same tolerance and gap; a scene is made anew when any of them changes.
        /// </summary>
        internal sealed class Scene
        {
            private List<Cycle> _plain;
            private List<Cycle> _full;
            private List<CurveSource> _curvesTraced;
            private List<Cycle> _curveCycles;
            private List<(DxfEntity Entity, string Source)> _fullTexts;
            private WayGrid _way;
            private WayGrid _fineWay;

            private Scene(
                CadDocument document,
                CadSpace space,
                Tolerance tolerance,
                DisplayBox? within,
                IReadOnlyCollection<string> candidates,
                double gap,
                double pixel,
                bool includeText,
                bool reused,
                double climb
            )
            {
                if (document == null)
                {
                    throw new ArgumentNullException(nameof(document));
                }

                if (space == null)
                {
                    throw new ArgumentNullException(nameof(space));
                }

                Document = document;
                Tolerance = tolerance;
                Within = within;
                Gap = gap;
                Pixel = pixel;
                Reused = reused;
                Climb = climb;
                Tol = Math.Max(tolerance.EqualPoint, 1E-9);
                TextEntities = includeText ? new List<(DxfEntity Entity, string Source)>() : null;
                Hidden = new HashSet<string>(
                    document.Layers.Where(l => !l.IsOn || l.IsFrozen).Select(l => l.Name),
                    StringComparer.OrdinalIgnoreCase
                );
                BlockBoxCache = new BlockBoxCache();
                DeferredInserts = new List<DxfBlockReference>();
                PlainRaws = new List<Raw>();
                Curves = new List<CurveSource>();
                Gather(
                    document,
                    space,
                    within,
                    tolerance,
                    climb,
                    Tol,
                    candidates,
                    Hidden,
                    BlockBoxCache,
                    PlainRaws,
                    Curves,
                    TextEntities,
                    DeferredInserts
                );
            }

            /// <summary>Gathers the objects for one search that is made once and may use them up.</summary>
            internal static Scene ForOnePoint(
                CadDocument document,
                CadSpace space,
                Tolerance tolerance,
                DisplayBox? within,
                IReadOnlyCollection<string> candidates,
                double gap,
                double pixel,
                bool includeText,
                double climb
            ) => new Scene(document, space, tolerance, within, candidates, gap, pixel, includeText, false, climb);

            /// <summary>Gathers the objects for searches for point after point, which leave them as they were.</summary>
            internal static Scene ForPoints(
                CadDocument document,
                CadSpace space,
                Tolerance tolerance,
                DisplayBox? within,
                IReadOnlyCollection<string> candidates,
                double gap,
                double pixel,
                bool includeText,
                double climb = 0.0
            ) => new Scene(document, space, tolerance, within, candidates, gap, pixel, includeText, true, climb);

            internal CadDocument Document { get; }

            internal Tolerance Tolerance { get; }

            internal DisplayBox? Within { get; }

            internal double Gap { get; }

            internal double Pixel { get; }

            /// <summary>The rise a line is taken within, the half pixel of the view; nought where there is no view.</summary>
            internal double Climb { get; }

            internal double Tol { get; }

            /// <summary>Whether the scene is asked again and again, so that what it gathered is left as it was.</summary>
            internal bool Reused { get; }

            internal HashSet<string> Hidden { get; }

            internal BlockBoxCache BlockBoxCache { get; }

            internal List<DxfBlockReference> DeferredInserts { get; }

            internal List<Raw> PlainRaws { get; }

            internal List<CurveSource> Curves { get; }

            internal List<(DxfEntity Entity, string Source)> TextEntities { get; }

            /// <summary>The area round a point, its outer loop and its islands; null where none is, as <see cref="CadBoundaryFinder.Find(CadDocument, CadSpace, GeoPoint2, Tolerance, DisplayBox?, IReadOnlyCollection{string}, double)"/>.</summary>
            internal IReadOnlyList<CadBoundaryLoop> Find(GeoPoint2 point) => CadBoundaryFinder.Find(this, point);

            /// <summary>Whether the faces of the whole scene are traced already, so that the next point only looks them up.</summary>
            internal bool Traced => _full != null;

            /// <summary>The cells the scene's objects reach, made once.</summary>
            internal WayGrid Way => _way ?? (_way = new WayGrid(this, WayCells));

            /// <summary>The same in cells a quarter as wide, made once where it is needed.</summary>
            internal WayGrid FineWay => _fineWay ?? (_fineWay = new WayGrid(this, FineWayCells));

            /// <summary>The faces of the plain edges alone, traced once.</summary>
            internal List<Cycle> PlainCycles()
            {
                if (_plain == null)
                {
                    var graph = new Graph(Tol);
                    graph.Build(Copies(PlainRaws), Gap, Pixel);
                    _plain = graph.Trace();
                }

                return _plain;
            }

            /// <summary>
            /// The faces of some curves alone. Those traced last are kept, for the cursor that moves about inside a wheel of
            /// 1,000 teeth: it is traced once and not on every move, which took it past 0.1 s.
            /// </summary>
            internal List<Cycle> CurveCycles(List<CurveSource> curves)
            {
                if (_curvesTraced == null || !_curvesTraced.SequenceEqual(curves))
                {
                    var raws = new List<Raw>(curves.Count * CurvePoints);
                    EmitCurveRaws(curves, raws, Tolerance, Tol);
                    var graph = new Graph(Tol);
                    graph.Build(raws, 0.0, 0.0);
                    _curveCycles = graph.Trace();
                    _curvesTraced = curves;
                }

                return _curveCycles;
            }

            /// <summary>
            /// The faces of every object, plain edges, blocks and curves, traced once; the text found in blocks comes out in
            /// <paramref name="inBlocks"/>, as it joins the text of the space for the islands.
            /// </summary>
            internal List<Cycle> FullCycles(out List<(DxfEntity Entity, string Source)> inBlocks)
            {
                if (_full == null)
                {
                    List<Raw> raws = Copies(PlainRaws);
                    var curves = new List<CurveSource>(Curves);
                    _fullTexts = TextEntities == null ? null : new List<(DxfEntity Entity, string Source)>();

                    if (DeferredInserts.Count > 0)
                    {
                        AppendInserts(
                            DeferredInserts,
                            Hidden,
                            Within,
                            Tolerance,
                            Climb,
                            Tol,
                            raws,
                            curves,
                            _fullTexts,
                            null,
                            BlockBoxCache
                        );
                    }

                    if (curves.Count > 0)
                    {
                        EmitCurveRaws(curves, raws, Tolerance, Tol);
                    }

                    var graph = new Graph(Tol);
                    graph.Build(raws, Gap, Pixel);
                    _full = graph.Trace();
                }

                inBlocks = _fullTexts ?? new List<(DxfEntity Entity, string Source)>();
                return _full;
            }

            // A graph cuts the edges it is built from, so each is built from edges of its own.
            private static List<Raw> Copies(List<Raw> raws) =>
                raws.Select(r => new Raw(r.Start, r.End, r.Bulge, r.Source, r.Curve, r.Param0, r.Param1)).ToList();
        }
    }
}
