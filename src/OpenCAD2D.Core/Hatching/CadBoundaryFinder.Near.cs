using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    public static partial class CadBoundaryFinder
    {
        // From this many curves, or plain edges, a point is searched round first: a smaller drawing is traced whole.
        private const int CrowdedCurves = 200;
        private const int CrowdedRaws = 5000;

        // The edges and curves of the first try round a point in a crowded drawing; each try after it takes four times as many.
        private const int NearItems = 64;

        // The cells along the longer side of the grid a way out is looked for in, and of the finer one that looks again
        // where no face was found near: a gap of 3 between two curves closes on the coarse one of a drawing 1,000 across.
        private const int WayCells = 1024;
        private const int FineWayCells = 4096;

        private static bool Crowded(Scene scene) =>
            scene.Curves.Count >= CrowdedCurves || scene.PlainRaws.Count >= CrowdedRaws;

        /// <summary>
        /// The smallest face round a point in a crowded drawing, without tracing the whole of it: a face is traced from the
        /// edges and curves nearest the point, and then from every object that reaches that face's box, which is the face of
        /// the whole drawing, as nothing left out reaches into it. Null where the tries would take half of the objects or
        /// more. Only for a search that closes no gaps. (Among 2,000 splines that all cross, a face a few units across is
        /// found from 64 of them in under 0.1 s, where tracing them all took 12 s.)
        /// </summary>
        private static Cycle NearFace(
            Scene scene,
            GeoPoint2 point,
            List<(DxfEntity Entity, string Source)> textEntities,
            out List<Cycle> cycles
        )
        {
            double tol = scene.Tol;
            int plain = scene.PlainRaws.Count;
            var boxes = new DisplayBox[plain + scene.Curves.Count];
            var reach = new double[boxes.Length];

            for (int i = 0; i < boxes.Length; i++)
            {
                if (i < plain)
                {
                    Raw raw = scene.PlainRaws[i];
                    boxes[i] = new DisplayBox(raw.MinX, raw.MinY, raw.MaxX, raw.MaxY);
                }
                else
                {
                    CurveSource curve = scene.Curves[i - plain];
                    boxes[i] = new DisplayBox(curve.MinX, curve.MinY, curve.MaxX, curve.MaxY);
                }

                reach[i] = Math.Max(
                    0.0,
                    Math.Max(
                        Math.Max(boxes[i].MinX - point.X, point.X - boxes[i].MaxX),
                        Math.Max(boxes[i].MinY - point.Y, point.Y - boxes[i].MaxY)
                    )
                );
            }

            var sorted = (double[])reach.Clone();
            Array.Sort(sorted);

            for (int count = NearItems; count < boxes.Length / 2; count *= 4)
            {
                CadProgressMeter.Current?.ThrowIfCancelled();
                double half = sorted[count - 1] + 2.0 * tol;
                var square = new DisplayBox(point.X - half, point.Y - half, point.X + half, point.Y + half);
                Cycle outer = TraceWithin(scene, point, boxes, square, null, out cycles);

                if (outer == null)
                {
                    continue;
                }

                DisplayBox face = OutlineBox(outer.Outline).Inflate(tol);
                int meeting = 0;

                foreach (DisplayBox box in boxes)
                {
                    meeting += Meets(box, face, tol) ? 1 : 0;
                }

                // A face so large that its box takes in far more than was tried is not yet the face: a wider try.
                if (meeting > Math.Max(4 * count, 4 * NearItems))
                {
                    continue;
                }

                var texts = textEntities == null ? null : new List<(DxfEntity Entity, string Source)>();
                outer = TraceWithin(scene, point, boxes, face, texts, out cycles);

                if (outer != null)
                {
                    textEntities?.AddRange(texts);
                    return outer;
                }
            }

            cycles = null;
            return null;
        }

        private static bool Meets(DisplayBox box, DisplayBox search, double tol) =>
            !(
                box.MaxX < search.MinX - tol
                || box.MinX > search.MaxX + tol
                || box.MaxY < search.MinY - tol
                || box.MinY > search.MaxY + tol
            );

        // The smallest face round a point of the edges, curves and INSERTs that reach a box, in the order of the scene.
        private static Cycle TraceWithin(
            Scene scene,
            GeoPoint2 point,
            DisplayBox[] boxes,
            DisplayBox search,
            List<(DxfEntity Entity, string Source)> texts,
            out List<Cycle> cycles
        )
        {
            double tol = scene.Tol;
            int plain = scene.PlainRaws.Count;
            var raws = new List<Raw>();
            var curves = new List<CurveSource>();

            for (int i = 0; i < boxes.Length; i++)
            {
                if (!Meets(boxes[i], search, tol))
                {
                    continue;
                }

                if (i < plain)
                {
                    Raw raw = scene.PlainRaws[i];
                    raws.Add(
                        new Raw(raw.Start, raw.End, raw.Bulge, raw.Source)
                        {
                            FarStart = raw.FarStart,
                            FarEnd = raw.FarEnd,
                        }
                    );
                }
                else
                {
                    curves.Add(scene.Curves[i - plain]);
                }
            }

            if (scene.DeferredInserts.Count > 0)
            {
                AppendInserts(
                    scene.DeferredInserts.Where(i => InsertMayOverlapBox(i, search, tol, scene.BlockBoxCache)).ToList(),
                    scene.Hidden,
                    scene.Within,
                    scene.Tolerance,
                    scene.Climb,
                    tol,
                    raws,
                    curves,
                    texts,
                    search,
                    scene.BlockBoxCache
                );
            }

            if (curves.Count > 0)
            {
                EmitCurveRaws(curves, raws, scene.Tolerance, tol);
            }

            DropIdleEndless(raws, search, tol);
            var graph = new Graph(tol);
            graph.Build(raws, scene.Gap, scene.Pixel);
            cycles = graph.Trace();
            return SmallestOuter(cycles, point, tol);
        }

        /// <summary>
        /// The cells of a grid over a drawing that its edges, curves and INSERTs reach. A point from whose cell a run of
        /// cells none reaches leads off the grid is joined to the far field by a way that crosses nothing, so no face is
        /// round it, however the drawing is traced.
        /// </summary>
        internal sealed class WayGrid
        {
            private readonly bool[] _reached;
            private bool[] _outside;
            private readonly double _left;
            private readonly double _bottom;
            private readonly double _cell;
            private readonly int _across;
            private readonly int _up;

            internal WayGrid(Scene scene, int cells)
            {
                double tol = scene.Tol;
                var inserts = new List<DisplayBox>();

                // Two RAYs or XLINEs may close an area far off the grid: then nothing is said to lead out.
                if (scene.PlainRaws.Exists(r => r.FarStart || r.FarEnd))
                {
                    return;
                }

                foreach (DxfBlockReference insert in scene.DeferredInserts)
                {
                    // One of no known box may stand anywhere: then nothing is said to lead out.
                    if (PlacedInsertBox(insert, scene.BlockBoxCache, out DisplayBox box) != 1 || !box.IsFinite)
                    {
                        return;
                    }

                    inserts.Add(box);
                }

                double minX = double.PositiveInfinity;
                double minY = double.PositiveInfinity;
                double maxX = double.NegativeInfinity;
                double maxY = double.NegativeInfinity;

                void Take(double lowX, double lowY, double highX, double highY)
                {
                    minX = Math.Min(minX, lowX);
                    minY = Math.Min(minY, lowY);
                    maxX = Math.Max(maxX, highX);
                    maxY = Math.Max(maxY, highY);
                }

                foreach (Raw raw in scene.PlainRaws)
                {
                    Take(raw.MinX, raw.MinY, raw.MaxX, raw.MaxY);
                }

                foreach (CurveSource curve in scene.Curves)
                {
                    Take(curve.MinX, curve.MinY, curve.MaxX, curve.MaxY);
                }

                foreach (DisplayBox box in inserts)
                {
                    Take(box.MinX, box.MinY, box.MaxX, box.MaxY);
                }

                double longer = Math.Max(maxX - minX, maxY - minY);

                if (!(longer > 0.0) || double.IsInfinity(longer))
                {
                    return;
                }

                _cell = Math.Max(longer / cells, 16.0 * tol);
                _left = minX - 2.0 * _cell;
                _bottom = minY - 2.0 * _cell;
                _across = (int)Math.Ceiling((maxX - minX) / _cell) + 4;
                _up = (int)Math.Ceiling((maxY - minY) / _cell) + 4;
                _reached = new bool[_across * _up];

                foreach (Raw raw in scene.PlainRaws)
                {
                    CadProgressMeter.Current?.ThrowIfCancelled();

                    if (!raw.IsArc)
                    {
                        Mark(raw.Start, raw.End, 4.0 * tol);
                        continue;
                    }

                    Along(raw.At, 16, tol);
                }

                foreach (CurveSource curve in scene.Curves)
                {
                    CadProgressMeter.Current?.ThrowIfCancelled();
                    Along(curve.PointAt, ChordsOf(curve), tol);
                }

                foreach (DisplayBox box in inserts)
                {
                    Fill(box.MinX - 4.0 * tol, box.MinY - 4.0 * tol, box.MaxX + 4.0 * tol, box.MaxY + 4.0 * tol);
                }
            }

            // The chords of a curve, each widened by twice how far the curve leaves it at its quarters and middle.
            private void Along(Func<double, GeoPoint2> at, int chords, double tol)
            {
                GeoPoint2 from = at(0.0);

                for (int k = 1; k <= chords; k++)
                {
                    GeoPoint2 to = at((double)k / chords);
                    double away = 0.0;

                    for (int quarter = 1; quarter < 4; quarter++)
                    {
                        double share = quarter / 4.0;
                        GeoPoint2 on = at((k - 1 + share) / chords);
                        double dx = on.X - (from.X + (to.X - from.X) * share);
                        double dy = on.Y - (from.Y + (to.Y - from.Y) * share);
                        away = Math.Max(away, Math.Sqrt(dx * dx + dy * dy));
                    }

                    Mark(from, to, 2.0 * away + 4.0 * tol);
                    from = to;
                }
            }

            private void Mark(GeoPoint2 a, GeoPoint2 b, double margin)
            {
                double dx = b.X - a.X;
                double dy = b.Y - a.Y;

                int steps = 1 + (int)(Math.Sqrt(dx * dx + dy * dy) / (_cell / 2.0));
                double x = a.X;
                double y = a.Y;

                for (int k = 1; k <= steps; k++)
                {
                    double t = (double)k / steps;
                    double nextX = a.X + dx * t;
                    double nextY = a.Y + dy * t;
                    Fill(
                        Math.Min(x, nextX) - margin,
                        Math.Min(y, nextY) - margin,
                        Math.Max(x, nextX) + margin,
                        Math.Max(y, nextY) + margin
                    );
                    x = nextX;
                    y = nextY;
                }
            }

            private void Fill(double lowX, double lowY, double highX, double highY)
            {
                int x0 = Math.Max(0, (int)Math.Floor((lowX - _left) / _cell));
                int y0 = Math.Max(0, (int)Math.Floor((lowY - _bottom) / _cell));
                int x1 = Math.Min(_across - 1, (int)Math.Floor((highX - _left) / _cell));
                int y1 = Math.Min(_up - 1, (int)Math.Floor((highY - _bottom) / _cell));

                for (int y = y0; y <= y1; y++)
                {
                    for (int x = x0; x <= x1; x++)
                    {
                        _reached[y * _across + x] = true;
                    }
                }
            }

            /// <summary>Whether a way leads from a point off the grid through cells nothing reaches; false where none is found.</summary>
            internal bool LeadsOut(GeoPoint2 point)
            {
                if (_reached == null)
                {
                    return false;
                }

                double atX = Math.Floor((point.X - _left) / _cell);
                double atY = Math.Floor((point.Y - _bottom) / _cell);

                if (!(atX > 0 && atY > 0 && atX < _across - 1 && atY < _up - 1))
                {
                    return true;
                }

                return (_outside ?? (_outside = FromOutside()))[(int)atY * _across + (int)atX];
            }

            // Every cell joined to the border of the grid through cells nothing reaches, found once, so that each point
            // after it is only looked up.
            private bool[] FromOutside()
            {
                var outside = new bool[_reached.Length];
                var next = new Stack<int>();

                void Take(int at)
                {
                    if (!outside[at] && !_reached[at])
                    {
                        outside[at] = true;
                        next.Push(at);
                    }
                }

                for (int x = 0; x < _across; x++)
                {
                    Take(x);
                    Take((_up - 1) * _across + x);
                }

                for (int y = 0; y < _up; y++)
                {
                    Take(y * _across);
                    Take(y * _across + _across - 1);
                }

                while (next.Count > 0)
                {
                    CadProgressMeter.Current?.ThrowIfCancelled();
                    int at = next.Pop();
                    int x = at % _across;

                    if (x > 0)
                    {
                        Take(at - 1);
                    }

                    if (x < _across - 1)
                    {
                        Take(at + 1);
                    }

                    if (at >= _across)
                    {
                        Take(at - _across);
                    }

                    if (at < _reached.Length - _across)
                    {
                        Take(at + _across);
                    }
                }

                return outside;
            }
        }
    }
}
