using System;
using System.Collections.Generic;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    public sealed partial class CadDocument
    {
        // What is looked at where a tool overrules how entities are drawn: a second list of each space, made and mended as
        // the list of the objects is, which stays what picking, snaps and extents read. While nothing overrules there is
        // none, and the one list is given for both.
        private Dictionary<CadSpace, ShownList> _shown;
        private DisplayBuilder _shownBuilder;
        private DisplayBuilder _shownBeside;
        private int _shownRevision;
        private bool _composing;

        private sealed class ShownList
        {
            public DisplayList2 Own;
            public DisplayList2 List;
            public PickIndex Index;
            public bool Stale;

            // Set where the list is one kept from before layers were hidden, which the index was not made of.
            public bool Swapped;
            public readonly HashSet<string> Handles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            public readonly HashSet<string> Layers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            public readonly HashSet<string> Renamed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>Raised when what is looked at changes with no edit of the drawing: an overrule added or removed, a transient shown.</summary>
        internal event EventHandler ShownChanged;

        internal void RaiseShownChanged() => ShownChanged?.Invoke(this, EventArgs.Empty);

        /// <summary>The list of a space as it is looked at; <see cref="GetDisplay"/>'s where nothing overrules.</summary>
        internal DisplayList2 GetShownDisplay(CadSpace space) => GetShownDisplayUnder(space, null);

        /// <summary><see cref="GetShownDisplay"/>, for a plot that can be stopped.</summary>
        internal DisplayList2 GetShownDisplayUnder(CadSpace space, CadProgressMeter stop)
        {
            DisplayList2 own = GetDisplayUnder(space, stop);
            CadDrawOverrules overrules = CadDrawOverrules.Current;

            if (overrules == null)
            {
                _shown = null;
                _shownBuilder = null;
                return own;
            }

            // A tool that asks for the list while it draws into it gets the objects' own.
            if (_composing)
            {
                return own;
            }

            if (_shown == null || _shownRevision != CadDrawOverrules.Revision)
            {
                _shown = new Dictionary<CadSpace, ShownList>();
                _shownRevision = CadDrawOverrules.Revision;
                _shownBuilder = null;
            }

            if (_shownBuilder == null || !ReferenceEquals(_shownBeside, _builder))
            {
                _shownBuilder = NewScreenBuilder(Database);
                _shownBuilder.Overrules = overrules;
                _shownBeside = _builder;
            }
            else if (_shownBuilder.LayersWritten)
            {
                _shownBuilder.TakeNewLayers();
            }

            _shown.TryGetValue(space, out ShownList kept);

            if (kept != null && !kept.Stale && ReferenceEquals(kept.Own, own))
            {
                return kept.List;
            }

            if (!space.IsModel)
            {
                // A viewport shows model space as it is looked at.
                DisplayList2 model = GetShownDisplayUnder(ModelSpace, stop);
                _shownBuilder.UseModel(model);
            }

            // The old list may be patched where it is, so it is let go first: after a patch stopped part way the space is
            // drawn whole.
            _shown.Remove(space);
            _composing = true;
            DisplayList2 list;

            try
            {
                _shownBuilder.Stop = stop;
                _shownBuilder.Cancellation = stop?.Token ?? default;
                bool isModel = ReferenceEquals(space, ModelSpace);
                list =
                    kept != null && kept.Stale
                        ? _shownBuilder.Patch(
                            space.Block,
                            isModel,
                            kept.List,
                            kept.Handles,
                            kept.List.LayerMask(kept.Layers),
                            kept.Layers,
                            kept.Renamed
                        )
                        : _shownBuilder.Build(space.Block, isModel);
            }
            finally
            {
                _composing = false;

                if (_shownBuilder != null)
                {
                    _shownBuilder.Stop = null;
                    _shownBuilder.Cancellation = default;
                }
            }

            // The index of the list before is mended as that of the list of the objects is: built anew at every edit of a large
            // drawing, it would cost more than the edit.
            PickIndex index = kept != null && kept.Stale ? kept.Index : null;

            if (index != null && !index.TryUpdate(list, kept.Handles, kept.Layers.Count > 0, !kept.Swapped))
            {
                index = null;
            }

            if (_shown != null)
            {
                _shown[space] = new ShownList
                {
                    Own = own,
                    List = list,
                    Index = index,
                };
            }

            return list;
        }

        /// <summary>The index of <see cref="GetShownDisplay"/>'s list, for what is drawn: <see cref="GetPickIndex"/>'s where nothing overrules.</summary>
        internal PickIndex GetShownIndex(CadSpace space)
        {
            if (CadDrawOverrules.Current == null)
            {
                return GetPickIndex(space);
            }

            DisplayList2 list = GetShownDisplay(space);

            if (_shown == null || !_shown.TryGetValue(space, out ShownList kept))
            {
                return GetPickIndex(space);
            }

            if (kept.Index == null)
            {
                kept.Index = new PickIndex(list) { ByDrawOrder = (Database.SortEnts & 1) != 0 };
            }

            return kept.Index;
        }

        // An edit changed these entities and layers of a space since its list was made.
        private void StaleShown(
            CadSpace space,
            IEnumerable<string> handles,
            IEnumerable<string> layers,
            IEnumerable<string> renamed
        )
        {
            if (_shown == null || !_shown.TryGetValue(space, out ShownList kept))
            {
                return;
            }

            kept.Stale = true;
            kept.Handles.UnionWith(handles);
            kept.Layers.UnionWith(layers);
            kept.Renamed.UnionWith(renamed);
        }

        private void DropShown(CadSpace space) => _shown?.Remove(space);

        // What is looked at, where it was made of the list of the objects as that stands and nothing has changed it since: it is
        // kept with that list where a layer hidden keeps it. Null otherwise.
        private DisplayList2 CleanShown(CadSpace space)
        {
            if (_shown == null || !_shown.TryGetValue(space, out ShownList kept) || kept.Stale)
            {
                return null;
            }

            DisplayList2 own =
                _displays.TryGetValue(space, out DisplayList2 drawn) ? drawn
                : _stale.TryGetValue(space, out StaleDisplay stale) ? stale.List
                : null;
            return ReferenceEquals(kept.Own, own) ? kept.List : null;
        }

        // The list of the objects taken up again from one kept: what was looked at beside it then is taken up with it.
        private void TakeShownFrom(CadSpace space, StaleDisplay earlier, ICollection<string> changed)
        {
            if (
                _shown == null
                || earlier.Shown == null
                || earlier.ShownRevision != CadDrawOverrules.Revision
                || !_shown.TryGetValue(space, out ShownList kept)
            )
            {
                return;
            }

            var taken = new ShownList
            {
                List = earlier.Shown,
                Index = kept.Index,
                Stale = true,
                Swapped = true,
            };
            taken.Handles.UnionWith(earlier.Handles);
            taken.Layers.UnionWith(changed);
            taken.Renamed.UnionWith(earlier.Renamed);
            _shown[space] = taken;
        }
    }
}
