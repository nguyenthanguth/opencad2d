using System;
using System.Collections.Generic;

namespace OpenCAD2D
{
    /// <summary>
    /// How every layer was drawn when a display list was made, by name: what tells whether a list made before layers were hidden
    /// can be taken up again. It holds values alone, no record of the drawing, so that keeping it keeps no drawing alive after an
    /// undo has read another.
    /// </summary>
    internal sealed class CadLayerLooks
    {
        private readonly Dictionary<string, Look> _looks;

        internal CadLayerLooks(int layers)
        {
            _looks = new Dictionary<string, Look>(layers, StringComparer.OrdinalIgnoreCase);
        }

        internal void Add(string layer, Look look) => _looks[layer] = look;

        internal bool TryGet(string layer, out Look look) => _looks.TryGetValue(layer, out look);

        /// <summary>The layers switched off or frozen, by name, in no order.</summary>
        internal IEnumerable<string> HiddenLayers
        {
            get
            {
                foreach (KeyValuePair<string, Look> pair in _looks)
                {
                    if (!pair.Value.Visible)
                    {
                        yield return pair.Key;
                    }
                }
            }
        }

        /// <summary>The layers drawn otherwise than in <paramref name="older"/>, those made or gone since among them, by name.</summary>
        internal HashSet<string> ChangedSince(CadLayerLooks older)
        {
            var changed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (KeyValuePair<string, Look> pair in _looks)
            {
                if (!older._looks.TryGetValue(pair.Key, out Look was) || !pair.Value.Equals(was))
                {
                    changed.Add(pair.Key);
                }
            }

            foreach (string name in older._looks.Keys)
            {
                if (!_looks.ContainsKey(name))
                {
                    changed.Add(name);
                }
            }

            return changed;
        }

        /// <summary>Whether a layer of <paramref name="older"/> hides more here: switched off or frozen since.</summary>
        internal bool HidesSince(CadLayerLooks older)
        {
            foreach (KeyValuePair<string, Look> pair in _looks)
            {
                if (
                    older._looks.TryGetValue(pair.Key, out Look was)
                    && ((!pair.Value.Visible && was.Visible) || (pair.Value.Frozen && !was.Frozen))
                )
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>What a layer gives the entities drawn on it.</summary>
        internal readonly struct Look : IEquatable<Look>
        {
            private readonly bool _plottable;
            private readonly int _rgb;
            private readonly int _colorIndex;
            private readonly double _lineWeight;
            private readonly string _linetype;
            private readonly byte _alpha;
            private readonly int _overrides;

            public Look(
                bool visible,
                bool frozen,
                bool plottable,
                int rgb,
                int colorIndex,
                double lineWeight,
                string linetype,
                byte alpha,
                int overrides
            )
            {
                Visible = visible;
                Frozen = frozen;
                _plottable = plottable;
                _rgb = rgb;
                _colorIndex = colorIndex;
                _lineWeight = lineWeight;
                _linetype = linetype;
                _alpha = alpha;
                _overrides = overrides;
            }

            public bool Visible { get; }

            public bool Frozen { get; }

            public bool Equals(Look other) =>
                Visible == other.Visible && Frozen == other.Frozen && _overrides == other._overrides && DrawsAs(other);

            /// <summary>Whether entities on the layer are drawn as on <paramref name="other"/> where both are shown: all but on and frozen alike.</summary>
            public bool DrawsAs(Look other) =>
                _plottable == other._plottable
                && _rgb == other._rgb
                && _colorIndex == other._colorIndex
                && _lineWeight.Equals(other._lineWeight)
                && _alpha == other._alpha
                && string.Equals(_linetype, other._linetype, StringComparison.OrdinalIgnoreCase);

            public override bool Equals(object obj) => obj is Look look && Equals(look);

            public override int GetHashCode() => _rgb ^ (_colorIndex << 8) ^ (Visible ? 1 : 0);
        }
    }
}
