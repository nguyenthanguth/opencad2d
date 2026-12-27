using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The Start tab's contents (design StartTab): New with the templates, Open, Open a Sheet Set, and the recent drawings,
    /// searched by name and folder, sorted by the date opened, the name or the size, the pinned ones kept first.
    /// </summary>
    public sealed partial class MainViewModel
    {
        private string _recentSearch = string.Empty;
        private DelegateCommand _openSheetSetCommand;

        /// <summary>Gets the words By date opened, By name and By size, the sorts of the Start tab.</summary>
        public static IReadOnlyList<string> RecentSorts { get; } = new[] { "By date opened", "By name", "By size" };

        /// <summary>Gets or sets what is searched for in the name and folder of the recent drawings; empty shows all.</summary>
        public string RecentSearch
        {
            get => _recentSearch;
            set
            {
                if (Set(ref _recentSearch, value ?? string.Empty))
                {
                    RaiseStartLists();
                }
            }
        }

        /// <summary>Gets or sets the sort of the recent drawings, a place in <see cref="RecentSorts"/>; kept in the settings.</summary>
        public int RecentSort
        {
            get => _settings.RecentSort;
            set
            {
                if (value >= 0 && value < RecentSorts.Count && value != _settings.RecentSort)
                {
                    ChangeSettings(s => s.RecentSort = value);
                    Raise(nameof(RecentSort));
                    RaiseStartLists();

                    if (value == 2)
                    {
                        SortAgainOnceRead();
                    }
                }
            }
        }

        /// <summary>Gets the pinned recent drawings as the Start tab lists them.</summary>
        public IReadOnlyList<RecentDocumentViewModel> StartPinned => StartList(true);

        /// <summary>Gets the recent drawings not pinned as the Start tab lists them.</summary>
        public IReadOnlyList<RecentDocumentViewModel> StartRecent => StartList(false);

        /// <summary>Gets whether the search leaves a pinned drawing, so that the Pinned heading shows.</summary>
        public bool HasStartPinned => StartPinned.Count > 0;

        /// <summary>Gets whether the search leaves a drawing not pinned, so that the Recent heading shows.</summary>
        public bool HasStartRecent => StartRecent.Count > 0;

        /// <summary>Gets whether there are recent drawings and the search finds none of them.</summary>
        public bool IsStartSearchEmpty => HasRecentDocuments && !HasStartPinned && !HasStartRecent;

        /// <summary>Gets the command of Open a Sheet Set: OPENSHEETSET.</summary>
        public ICommand OpenSheetSetCommand =>
            _openSheetSetCommand ?? (_openSheetSetCommand = new DelegateCommand(_ => Execute("OPENSHEETSET")));

        /// <summary>
        /// The list of the ▾ beside New: the drawing templates of the template folder, QNEW's own ticked, then "Browse
        /// templates…", which is NEW with Select Template.
        /// </summary>
        /// <returns>The items.</returns>
        public IReadOnlyList<CadMenuItemViewModel> StartTemplateMenu()
        {
            string chosen = FindQnewTemplate(out _);
            var items = CadTemplate
                .FindIn(_settings.EffectiveTemplateFolder)
                .Select(path => new CadMenuItemViewModel(
                    Path.GetFileName(path),
                    () => NewDrawingFrom(path),
                    isChecked: chosen != null && SamePath(chosen, path)
                ))
                .ToList();

            if (items.Count > 0)
            {
                items.Add(CadMenuItemViewModel.Separator());
            }

            items.Add(
                new CadMenuItemViewModel("Browse templates…  ·  Ctrl+Shift+N", () => NewDrawingChoosingTemplate())
            );
            return items;
        }

        private IReadOnlyList<RecentDocumentViewModel> StartList(bool pinned)
        {
            IEnumerable<RecentDocumentViewModel> found = RecentDocuments.Where(d => d.IsPinned == pinned);
            string sought = _recentSearch.Trim();

            if (sought.Length > 0)
            {
                found = found.Where(d =>
                    d.Name.IndexOf(sought, StringComparison.OrdinalIgnoreCase) >= 0
                    || d.Folder.IndexOf(sought, StringComparison.OrdinalIgnoreCase) >= 0
                );
            }

            switch (RecentSort)
            {
                case 1:
                    found = found
                        .OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
                        .ThenBy(d => d.Path, StringComparer.Ordinal);
                    break;
                case 2:
                    // The largest first; a file not read, or gone, has no size and comes last.
                    found = found
                        .OrderByDescending(d => d.Length)
                        .ThenBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
                        .ThenBy(d => d.Path, StringComparer.Ordinal);
                    break;
            }

            return found.ToList();
        }

        private void RaiseStartLists()
        {
            Raise(nameof(StartPinned));
            Raise(nameof(StartRecent));
            Raise(nameof(HasStartPinned));
            Raise(nameof(HasStartRecent));
            Raise(nameof(IsStartSearchEmpty));
        }

        /// <summary>The sorting by size once the sizes asked for were read off the window's thread; a test waits for it.</summary>
        internal Task RecentSorted { get; private set; } = Task.CompletedTask;

        // The sizes are read off the window's thread, a file on a share that is gone holding nobody up.
        private void SortAgainOnceRead()
        {
            TaskScheduler window =
                System.Threading.SynchronizationContext.Current == null
                    ? TaskScheduler.Default
                    : TaskScheduler.FromCurrentSynchronizationContext();
            RecentSorted = Task.WhenAll(RecentDocuments.Select(d => d.WhenRead()))
                .ContinueWith(_ => RaiseStartLists(), window);
        }
    }
}
