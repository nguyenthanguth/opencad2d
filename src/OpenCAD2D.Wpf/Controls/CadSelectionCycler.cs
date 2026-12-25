using System;
using System.Collections.Generic;
using GeometryHelper.Geometry;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// Selection cycling with Shift+Space, as AutoCAD's: once armed, each click at the same place selects the next of the
    /// objects that lie there, in place of the one before, the nearest first (of those as near, the one drawn on top) and
    /// round again; a click elsewhere starts over at the first there. Esc disarms it.
    /// </summary>
    internal sealed class CadSelectionCycler
    {
        private GeoPoint2 _at;
        private IReadOnlyList<string> _found = Array.Empty<string>();
        private int _index = -1;
        private IReadOnlyList<string> _chosen = Array.Empty<string>();

        /// <summary>Gets whether Shift+Space armed it.</summary>
        public bool IsArmed { get; private set; }

        /// <summary>Arms it for the clicks that follow.</summary>
        public void Arm()
        {
            IsArmed = true;
            _index = -1;
            _chosen = Array.Empty<string>();
        }

        /// <summary>Disarms it, the selection made kept.</summary>
        public void Disarm()
        {
            IsArmed = false;
            _index = -1;
            _found = Array.Empty<string>();
            _chosen = Array.Empty<string>();
        }

        /// <summary>
        /// A click with it armed, at the Command prompt or "Select objects:": the next object at the place selected, or taken
        /// by the prompt, in place of the last.
        /// </summary>
        /// <returns>The handle selected; null where nothing lies there.</returns>
        public string Next(
            CadDocument document,
            CadSpace space,
            GeoPoint2 at,
            double aperture,
            CadCommandSession session = null
        )
        {
            IReadOnlyList<string> found = CadViewportClips.WithoutPartners(
                document,
                document.GetPickIndex(space).Pick(at.X, at.Y, aperture)
            );
            bool selecting = session != null && session.IsRunning;
            bool same = _index >= 0 && (at - _at).Length <= aperture && found.Count == _found.Count;

            for (int i = 0; same && i < found.Count; i++)
            {
                same = string.Equals(found[i], _found[i], StringComparison.OrdinalIgnoreCase);
            }

            if (selecting && _chosen.Count > 0)
            {
                session.FeedSelection(_chosen, true);
            }
            else if (!selecting)
            {
                document.Selection.Remove(_chosen);
            }

            if (found.Count == 0)
            {
                _index = -1;
                _chosen = Array.Empty<string>();
                return null;
            }

            _index = same ? (_index + 1) % found.Count : 0;
            _found = found;
            _at = at;

            // The prompt takes the objects of a group and checks its own filter; at the Command prompt PICKADD 0 replaces.
            _chosen = document.WithGroups(new[] { found[_index] });

            if (selecting)
            {
                session.FeedSelection(new[] { found[_index] }, false);
            }
            else
            {
                if (document.PickAdd == 0)
                {
                    document.Selection.Clear();
                }

                document.Selection.Add(_chosen);
            }

            return found[_index];
        }
    }
}
