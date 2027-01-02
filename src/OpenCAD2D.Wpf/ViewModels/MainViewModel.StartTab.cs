using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using System.Windows.Threading;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The Start tab's contents (design StartTab): New with the templates, Open, Open a Sheet Set, and the recent drawings,
    /// searched by name and folder, sorted by the date opened, the name or the size, the pinned ones kept first.
    /// </summary>
    public sealed partial class MainViewModel
    {
        // Cards made at once, and then at each turn of the window: a card takes some 6 ms to make, so 50 made together
        // would hold the window a third of a second.
        private const int CardsAtOnce = 16;
        private const int CardsAtATurn = 8;

        private readonly ObservableCollection<RecentDocumentViewModel> _startPinned =
            new ObservableCollection<RecentDocumentViewModel>();
        private readonly ObservableCollection<RecentDocumentViewModel> _startRecent =
            new ObservableCollection<RecentDocumentViewModel>();
        private bool _isMoreStartPosted;

        private string _recentSearch = string.Empty;
        private DelegateCommand _openSheetSetCommand;

        /// <summary>Gets the words By date opened, By name and By size, the sorts of the Start tab.</summary>
        public static IReadOnlyList<string> RecentSorts { get; } =
            new[]
            {
                CadTexts.Get("ui.main.by-date-opened"),
                CadTexts.Get("ui.main.by-name"),
                CadTexts.Get("ui.main.by-size"),
            };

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

        /// <summary>
        /// Gets the pinned recent drawings as the Start tab lists them. The list is changed in place, so that a row or card that
        /// stays is not made again; past the first 16, rows come a few at each turn of the window.
        /// </summary>
        public IReadOnlyList<RecentDocumentViewModel> StartPinned => _startPinned;

        /// <summary>Gets the recent drawings not pinned as the Start tab lists them, changed as <see cref="StartPinned"/> is.</summary>
        public IReadOnlyList<RecentDocumentViewModel> StartRecent => _startRecent;

        /// <summary>Gets whether the search leaves a pinned drawing, so that the Pinned heading shows.</summary>
        public bool HasStartPinned => _startPinned.Count > 0;

        /// <summary>Gets whether the search leaves a drawing not pinned, so that the Recent heading shows.</summary>
        public bool HasStartRecent => _startRecent.Count > 0;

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
        public IReadOnlyList<CadMenuItemViewModel> StartTemplateMenu() =>
            TemplateItems(ReadTemplates(_settings.QnewTemplate, _settings.EffectiveTemplateFolder));

        /// <summary>Reads QNEW's template and the templates of a folder; a test reads slowly here.</summary>
        internal Func<string, string, (string Chosen, IReadOnlyList<string> Found)> TemplateReader { get; set; } =
            ReadTemplates;

        /// <summary>The thread that read the template folder last for <see cref="StartTemplateMenuAsync"/>.</summary>
        internal int TemplatesReadOnThread { get; private set; }

        // How long the menu waits for the folder before it opens without it: a local folder is read well within it.
        private const int TemplateMenuWaitsMilliseconds = 200;

        // The read of the template folder under way or last done, and what the last one found, each with what it was asked
        // for: a second click while a folder is read starts no second read.
        private ((string, string) Asked, Task<(string Chosen, IReadOnlyList<string> Found)> Read) _templateRead;
        private ((string, string) Asked, (string Chosen, IReadOnlyList<string> Found) Read)? _templatesKnown;

        /// <summary>
        /// <see cref="StartTemplateMenu"/> with the template folder read off the window's thread, as a folder on a share that
        /// answers slowly would hold the window; the items are made on the thread that asks.
        /// </summary>
        internal async Task<IReadOnlyList<CadMenuItemViewModel>> StartTemplateMenuAsync()
        {
            (string, string) asked = (_settings.QnewTemplate, _settings.EffectiveTemplateFolder);
            return TemplateItems(Known(asked, await ReadingTemplates(asked)));
        }

        /// <summary>
        /// The list of the ▾ beside New as it can be shown now: the whole list where the folder is read within 200
        /// milliseconds, and <paramref name="rest"/> null; else what was last read of it, "Reading the template folder…" and
        /// "Browse templates…", and <paramref name="rest"/> gives the whole list when the folder has answered, which on a share
        /// that is gone takes some 20 seconds.
        /// </summary>
        /// <param name="rest">The whole list when it comes; null where the items given are whole.</param>
        /// <returns>The items.</returns>
        internal IReadOnlyList<CadMenuItemViewModel> StartTemplateMenuAtOnce(
            out Task<IReadOnlyList<CadMenuItemViewModel>> rest
        )
        {
            (string, string) asked = (_settings.QnewTemplate, _settings.EffectiveTemplateFolder);
            Task<(string Chosen, IReadOnlyList<string> Found)> reading = ReadingTemplates(asked);

            if (Task.WaitAny(new Task[] { reading }, TemplateMenuWaitsMilliseconds) == 0)
            {
                rest = null;
                return TemplateItems(Known(asked, reading.GetAwaiter().GetResult()));
            }

            rest = StartTemplateMenuAsync();
            (string Chosen, IReadOnlyList<string> Found) known =
                _templatesKnown is var (of, read) && of == asked ? read : (null, new string[0]);
            var items = TemplateItems(known).ToList();

            // Before "Browse templates…", under what is known.
            items.Insert(
                items.Count - 1,
                new CadMenuItemViewModel(
                    CadTexts.Get("ui.main.reading-the-template-folder"),
                    () => { },
                    false,
                    CadTexts.Get("ui.main.tip.it-has-not-answered-yet")
                )
            );
            return items;
        }

        private Task<(string Chosen, IReadOnlyList<string> Found)> ReadingTemplates((string, string) asked)
        {
            if (_templateRead.Read == null || _templateRead.Read.IsCompleted || _templateRead.Asked != asked)
            {
                Func<string, string, (string, IReadOnlyList<string>)> reader = TemplateReader;
                (string named, string folder) = asked;
                _templateRead = (
                    asked,
                    Task.Run(() =>
                    {
                        TemplatesReadOnThread = Environment.CurrentManagedThreadId;
                        return reader(named, folder);
                    })
                );
            }

            return _templateRead.Read;
        }

        private (string Chosen, IReadOnlyList<string> Found) Known(
            (string, string) asked,
            (string Chosen, IReadOnlyList<string> Found) read
        )
        {
            _templatesKnown = (asked, read);
            return read;
        }

        // QNEW's template and the templates of the folder: what of the menu is read from the disk.
        private static (string Chosen, IReadOnlyList<string> Found) ReadTemplates(string named, string folder) =>
            (named.Length == 0 ? null : CadTemplate.Find(named, folder), CadTemplate.FindIn(folder));

        private IReadOnlyList<CadMenuItemViewModel> TemplateItems((string Chosen, IReadOnlyList<string> Found) read)
        {
            string chosen = read.Chosen;
            var items = read
                .Found.Select(path => new CadMenuItemViewModel(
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
                new CadMenuItemViewModel(CadTexts.Get("ui.main.browse-templates-ctrl-shift-n"), () =>
                    NewDrawingChoosingTemplate()
                )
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
            int left = CardsAtOnce;
            bool whole = Show(_startPinned, StartList(true), ref left);
            whole &= Show(_startRecent, StartList(false), ref left);

            if (!whole)
            {
                PostMoreStart();
            }

            Raise(nameof(HasStartPinned));
            Raise(nameof(HasStartRecent));
            Raise(nameof(IsStartSearchEmpty));
        }

        // Makes a list what is found. The rows that stand in their places stay as they are; a row moved is made again by the
        // window as a new one is, so both count against what is made at once. False where rows are left to add.
        private static bool Show(
            ObservableCollection<RecentDocumentViewModel> shown,
            IReadOnlyList<RecentDocumentViewModel> found,
            ref int left
        )
        {
            var stay = new HashSet<RecentDocumentViewModel>(found);

            for (int i = shown.Count - 1; i >= 0; i--)
            {
                if (!stay.Contains(shown[i]))
                {
                    shown.RemoveAt(i);
                }
            }

            for (int i = 0; i < found.Count; i++)
            {
                if (i < shown.Count && ReferenceEquals(shown[i], found[i]))
                {
                    continue;
                }

                if (left == 0)
                {
                    while (shown.Count > i)
                    {
                        shown.RemoveAt(shown.Count - 1);
                    }

                    return false;
                }

                int at = shown.IndexOf(found[i]);

                if (at >= 0)
                {
                    shown.Move(at, i);
                }
                else
                {
                    shown.Insert(i, found[i]);
                }

                left--;
            }

            return true;
        }

        private void PostMoreStart()
        {
            if (_isMoreStartPosted)
            {
                return;
            }

            _isMoreStartPosted = true;

            // Below the drawing and the keys, so that the window shows the first cards and answers before the rest are made.
            Dispatcher.CurrentDispatcher.BeginInvoke(
                DispatcherPriority.Background,
                new Action(() =>
                {
                    _isMoreStartPosted = false;
                    int left = CardsAtATurn;
                    bool whole = Show(_startPinned, StartList(true), ref left);
                    whole &= Show(_startRecent, StartList(false), ref left);
                    Raise(nameof(HasStartPinned));
                    Raise(nameof(HasStartRecent));

                    if (!whole)
                    {
                        PostMoreStart();
                    }
                })
            );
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
            Task all = Task.WhenAll(RecentDocuments.Select(d => d.WhenRead()));

            // A share that is gone answers after 20 s: the files that answered are sorted half a second on.
            Task.WhenAny(all, Task.Delay(500))
                .ContinueWith(
                    _ =>
                    {
                        if (!all.IsCompleted)
                        {
                            RaiseStartLists();
                        }
                    },
                    window
                );
            RecentSorted = all.ContinueWith(_ => RaiseStartLists(), window);
        }
    }
}
