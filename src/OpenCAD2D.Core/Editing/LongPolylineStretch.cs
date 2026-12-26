using System.Collections.Generic;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The stretch preview of one long polyline of straight segments: the chain is drawn once, and each cursor point moves only
    /// its hot vertices in a copy of the chain's points, so that a grip of a polyline of 100 000 vertices follows the cursor in
    /// a few milliseconds, where a copy of the drawing's entity, stretched and drawn anew, took some 400.
    /// </summary>
    internal sealed class LongPolylineStretch
    {
        /// <summary>A polyline of fewer vertices is copied and drawn anew at each cursor point, which takes a few
        /// milliseconds.</summary>
        internal const int LeastVertices = 1000;

        private readonly DisplayPolyline2 _chain;
        private readonly double[] _xy;
        private readonly List<int> _hot;

        private LongPolylineStretch(DisplayPolyline2 chain, double[] xy, List<int> hot)
        {
            _chain = chain;
            _xy = xy;
            _hot = hot;
        }

        /// <summary>
        /// The preview of the hot grips of one entity, where it is a polyline of <see cref="LeastVertices"/> vertices or more,
        /// of no width and no arc, drawn as one chain of its vertices; null for any other, which is stretched as a copy.
        /// </summary>
        internal static LongPolylineStretch Of(
            CadDocument document,
            IReadOnlyList<string> handles,
            IReadOnlyDictionary<string, List<int>> hotIndices
        )
        {
            if (
                handles.Count != 1
                || !(document.FindEntity(handles[0]) is DxfPolyline line)
                || line.NumberOfVertices < LeastVertices
                || line.HasWidth
            )
            {
                return null;
            }

            int n = line.NumberOfVertices;
            int segments = line.Closed ? n : n - 1;

            for (int i = 0; i < segments; i++)
            {
                if (line.GetBulgeAt(i) != 0.0)
                {
                    return null;
                }
            }

            // Grip i is vertex i below n, and above it the middle of segment i - n, which takes both its ends with it.
            var moved = new bool[n];

            foreach (int index in hotIndices[handles[0]])
            {
                if (index < 0 || index >= n + segments)
                {
                    return null;
                }

                moved[index < n ? index : index - n] = true;

                if (index >= n)
                {
                    moved[(index - n + 1) % n] = true;
                }
            }

            IReadOnlyList<DisplayItem2> drawn = new DisplayBuilder(document.Database, document)
                .AsOnSheetOf(document)
                .BuildLoose(new DxfEntity[] { line });

            if (drawn.Count != 1 || !(drawn[0] is DisplayPolyline2 chain) || chain.IsSampled || chain.Count != n)
            {
                return null;
            }

            var hot = new List<int>();

            for (int i = 0; i < n; i++)
            {
                if (moved[i])
                {
                    hot.Add(i);
                }
            }

            var xy = new double[2 * n];

            for (int i = 0; i < n; i++)
            {
                xy[2 * i] = chain.VertexX(i);
                xy[(2 * i) + 1] = chain.VertexY(i);
            }

            return new LongPolylineStretch(chain, xy, hot);
        }

        /// <summary>The chain with its hot vertices moved by <paramref name="offset"/>.</summary>
        internal IReadOnlyList<DisplayItem2> Moved(GeoVector2 offset)
        {
            var xy = (double[])_xy.Clone();

            foreach (int i in _hot)
            {
                xy[2 * i] += offset.X;
                xy[(2 * i) + 1] += offset.Y;
            }

            return new DisplayItem2[]
            {
                new DisplayPolyline2(xy, _chain.Closed, _chain.Style, _chain.Handle, _chain.Layer),
            };
        }
    }
}
