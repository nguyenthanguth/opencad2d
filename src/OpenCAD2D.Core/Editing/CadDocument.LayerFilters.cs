using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// The layer filter the drawing looks through: the one chosen in the Layer manager's tree, whether it is inverted, and
    /// whether the layer box of the ribbon lists only the layers it lets through (AutoCAD's Apply layer filter to layer toolbar).
    /// </summary>
    public sealed partial class CadDocument
    {
        private IReadOnlyList<string> _layerFilterPath;
        private DxfDatabase _layerFilterDatabase;
        private bool _invertLayerFilter;
        private bool _layerFilterOnToolbar;

        /// <summary>Raised when the chosen layer filter, its inversion or the use of it for the layer box changes.</summary>
        public event EventHandler LayerFilterChanged;

        /// <summary>
        /// Gets or sets the names, from the top, of the filter the Layer manager lists the layers of: <c>Steel</c>, <c>Beams</c> for
        /// the filter Beams nested in Steel; the name of one of the three AutoCAD makes (All Used Layers); empty for All. Read from
        /// the filter the drawing marks as current (group 290 of its XRECORD) until first set.
        /// </summary>
        public IReadOnlyList<string> LayerFilterPath
        {
            get
            {
                EnsureLayerFilterInitialized();
                return _layerFilterPath ?? Array.Empty<string>();
            }
            set
            {
                EnsureLayerFilterInitialized();
                IReadOnlyList<string> wanted = value ?? Array.Empty<string>();

                if (SamePath(_layerFilterPath ?? Array.Empty<string>(), wanted))
                {
                    return;
                }

                _layerFilterPath = wanted.Count == 0 ? null : wanted;
                LayerFilterChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        private static IReadOnlyList<string> ReadMarkedLayerFilter(DxfDatabase database)
        {
            CadLayerFilter marked = CadLayerFilters
                .All(CadLayerFilters.Read(database))
                .FirstOrDefault(f => f.IsCurrent);
            return marked?.Path ?? Array.Empty<string>();
        }

        // The names of the filter the drawing marks as current, for what writes the whole tree.
        internal IReadOnlyList<string> MarkedLayerFilter() => ReadMarkedLayerFilter(Database);

        // A tool wrote the tree (OpenCAD2D.Mgd): the chosen filter follows a mark it moved, and falls back to All where it
        // is gone.
        internal void FollowMarkedLayerFilter(IReadOnlyList<string> before)
        {
            if (_layerFilterDatabase == null)
            {
                return;
            }

            IReadOnlyList<string> marked = ReadMarkedLayerFilter(Database);
            IReadOnlyList<string> previous = _layerFilterPath ?? Array.Empty<string>();

            if (!SamePath(marked, before))
            {
                LayerFilterPath = marked;
            }
            else if (!FilterExists(Database, previous))
            {
                LayerFilterPath = null;
            }
        }

        private static bool IsDynamicFilter(IReadOnlyList<string> path) =>
            path.Count == 1
            && CadLayerFilters.Dynamic.Any(d => string.Equals(d.Key, path[0], StringComparison.OrdinalIgnoreCase));

        private static bool FilterExists(DxfDatabase database, IReadOnlyList<string> path) =>
            path.Count == 0
            || IsDynamicFilter(path)
            || CadLayerFilters.Find(CadLayerFilters.Read(database), path) != null;

        private void EnsureLayerFilterInitialized()
        {
            if (_layerFilterDatabase == null)
            {
                _layerFilterDatabase = Database;
                IReadOnlyList<string> marked = ReadMarkedLayerFilter(Database);
                _layerFilterPath = marked.Count == 0 ? null : marked;
            }
            else if (!ReferenceEquals(_layerFilterDatabase, Database))
            {
                SyncLayerFilter();
            }
        }

        /// <summary>
        /// Re-reads the drawing's marked current layer filter when the drawing has been rebound (Undo, Redo, rollback),
        /// comparing the mark in the previous drawing with the mark in <see cref="Database"/> so in-place edits such as
        /// <see cref="CadLayerFilters.Rename"/> stay in sync without a cached mark. When the mark is unchanged, the chosen
        /// filter survives unless the undo removed it, in which case it falls back to All.
        /// </summary>
        private void SyncLayerFilter()
        {
            if (_layerFilterDatabase == null || ReferenceEquals(_layerFilterDatabase, Database))
            {
                return;
            }

            DxfDatabase previousDatabase = _layerFilterDatabase;
            _layerFilterDatabase = Database;
            IReadOnlyList<string> oldMarked = ReadMarkedLayerFilter(previousDatabase);
            IReadOnlyList<string> marked = ReadMarkedLayerFilter(Database);
            IReadOnlyList<string> previous = _layerFilterPath ?? Array.Empty<string>();

            if (!SamePath(marked, oldMarked))
            {
                _layerFilterPath = marked.Count == 0 ? null : marked;
            }
            else if (!FilterExists(Database, previous))
            {
                _layerFilterPath = null;
            }
            else
            {
                return;
            }

            if (!SamePath(previous, _layerFilterPath ?? Array.Empty<string>()))
            {
                LayerFilterChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        /// <summary>Gets or sets whether the layers the filter lets through are left out and the others listed, as the Layer manager's Invert filter does.</summary>
        public bool InvertLayerFilter
        {
            get => _invertLayerFilter;
            set
            {
                if (_invertLayerFilter != value)
                {
                    _invertLayerFilter = value;
                    LayerFilterChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        /// <summary>Gets or sets whether the layer box lists only the layers the filter lets through, the current layer always among them.</summary>
        public bool ApplyLayerFilterToToolbar
        {
            get => _layerFilterOnToolbar;
            set
            {
                if (_layerFilterOnToolbar != value)
                {
                    _layerFilterOnToolbar = value;
                    LayerFilterChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        /// <summary>
        /// Writes the filter the Layer manager has chosen into the drawing as the current one (group 290), one undo step, unless the
        /// drawing marks it already. A filter AutoCAD makes is not written: All marks none.
        /// </summary>
        /// <returns>What came of it.</returns>
        public CadEditResult KeepLayerFilter()
        {
            IReadOnlyList<string> path = LayerFilterPath;
            return CadLayerFilters.SetCurrent(this, IsDynamicFilter(path) ? Array.Empty<string>() : path);
        }

        /// <summary>
        /// Gets the layers the layer box lists: all of them, or where <see cref="ApplyLayerFilterToToolbar"/> is on those the chosen
        /// filter lets through (the others where <see cref="InvertLayerFilter"/> is on) and the current layer; in no order.
        /// </summary>
        /// <returns>The layers.</returns>
        public IReadOnlyList<CadLayerInfo> ToolbarLayers()
        {
            if (!_layerFilterOnToolbar)
            {
                return Layers;
            }

            HashSet<string> shown = CadLayerFilters.Visible(Database, LayerFilterPath, _invertLayerFilter, null);
            return Layers
                .Where(l =>
                    shown.Contains(l.Name) || string.Equals(l.Name, Database.Clayer, StringComparison.OrdinalIgnoreCase)
                )
                .ToList();
        }

        private static bool SamePath(IReadOnlyList<string> a, IReadOnlyList<string> b) =>
            a.Count == b.Count
            && a.Zip(b, (x, y) => string.Equals(x, y, StringComparison.OrdinalIgnoreCase)).All(same => same);
    }
}
