using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Windows.Media;
using GeometryHelper.Dxf;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The file tabs over the canvas, as AutoCAD 2021's: Start, then the open drawings in the order opened or dragged into;
    /// FILETAB and FILETABCLOSE show and hide the strip. The Start tab is no drawing: while it is shown the window is as with
    /// none open, and the drawings stay open behind it.
    /// </summary>
    public sealed partial class MainViewModel
    {
        private const int PreviewWidth = 134;
        private const int PreviewHeight = 86;

        private readonly CadTabOrder<KnownFile> _tabOrder = new CadTabOrder<KnownFile>();
        private readonly Dictionary<KnownFile, FileTabViewModel> _tabs = new Dictionary<KnownFile, FileTabViewModel>();
        private FileTabViewModel _startTab;

        private readonly ConditionalWeakTable<CadDocument, TabPictures> _tabPictures =
            new ConditionalWeakTable<CadDocument, TabPictures>();

        /// <summary>Gets the tabs of the strip: Start (unless STARTMODE is 0), then the open drawings.</summary>
        public ObservableCollection<FileTabViewModel> FileTabs { get; } = new ObservableCollection<FileTabViewModel>();

        /// <summary>Gets or sets whether the file tabs are shown over the canvas (FILETAB, FILETABCLOSE, View › Interface).</summary>
        public bool IsFileTabsShown
        {
            get => _settings.FileTabsShown;
            set
            {
                if (_settings.FileTabsShown != value)
                {
                    ChangeSettings(s => s.FileTabsShown = value);
                    Raise(nameof(IsFileTabsShown));
                    LeaveStartWithoutItsTab();
                }
            }
        }

        // With the strip off, or STARTMODE 0, there is no Start tab: it shows only where no drawing is open.
        private void LeaveStartWithoutItsTab()
        {
            KnownFile last = _tabOrder.Step(null, -1);

            if (!(_settings.FileTabsShown && _settings.StartTabShown) && _current == null && last?.Document != null)
            {
                Show(last);
            }
        }

        /// <summary>Gets whether no drawing is shown: the Start tab, or the start screen with none open.</summary>
        public bool IsStartShown => _current == null;

        /// <summary>Shows the Start tab: the drawing shown keeps its command and is shown again by its tab.</summary>
        public void ShowStart()
        {
            if (_current == null)
            {
                return;
            }

            KeepOpenTextEditor();
            CadDocument old = _current.Document;
            PluginDocuments.RaiseToBeDeactivated(old);
            old.Selection.Changed -= OnSelectionChanged;
            _pendingOptions.Clear();
            _pendingGate = null;
            ClearCalcWaiting();
            HideTableCell();
            _current = null;
            ShowNothing();
        }

        /// <summary>A click on a tab: its drawing shown, or the Start tab.</summary>
        /// <param name="tab">The tab.</param>
        public void ActivateTab(FileTabViewModel tab)
        {
            if (tab == null || PluginDocuments.IsActivationLocked)
            {
                return;
            }

            if (tab.IsStart)
            {
                ShowStart();
            }
            else if (tab.File is KnownFile file && file.Document != null && file != _current)
            {
                Show(file);
            }
        }

        /// <summary>The cross or the middle button on a tab: CLOSE of its drawing, with its question. Start stays.</summary>
        /// <param name="tab">The tab.</param>
        /// <returns>Whether the drawing was closed.</returns>
        public bool CloseTab(FileTabViewModel tab) =>
            tab?.File is KnownFile file && file.Document != null && CloseDocument(file.Document);

        /// <summary>A tab dragged to another place among the drawings, never before Start.</summary>
        /// <param name="tab">The tab.</param>
        /// <param name="index">The place among the drawings, 0 the first after Start.</param>
        public void MoveTab(FileTabViewModel tab, int index)
        {
            if (tab?.File is KnownFile file && _tabOrder.Move(file, index))
            {
                SyncFileTabs();
            }
        }

        /// <summary>Ctrl+Tab and Ctrl+Shift+Tab, Ctrl+F6: the next or previous drawing in tab order, Start passed over.</summary>
        /// <param name="step">1 for the next, -1 for the one before.</param>
        public void NextDrawing(int step)
        {
            SyncFileTabs();
            KnownFile next = _tabOrder.Step(_current, step);

            if (next != null && next != _current)
            {
                Show(next);
            }
        }

        /// <summary>
        /// The menu of a tab: that of its row in the DRAWINGS list, or New, Open, Save All and Close All for Start and for the
        /// empty part of the strip (a null tab).
        /// </summary>
        /// <param name="tab">The tab under the cursor, or null.</param>
        /// <returns>The items.</returns>
        public IReadOnlyList<CadMenuItemViewModel> TabMenu(FileTabViewModel tab) =>
            tab?.File is KnownFile file && file.Document != null
                ? RowMenu(new FileRowViewModel(false, tab.Name, file.Path, null), false)
                : FileListMenu();

        /// <summary>Gets the list of the » button: every open drawing in tab order, the one shown ticked.</summary>
        /// <returns>The items.</returns>
        public IReadOnlyList<CadMenuItemViewModel> TabListMenu()
        {
            SyncFileTabs();
            return FileTabs
                .Where(t => !t.IsStart)
                .Select(t => new CadMenuItemViewModel(t.Label, () => ActivateTab(t), isChecked: t.IsCurrent))
                .ToList();
        }

        /// <summary>Brings the tabs up to date with the drawings open, their names, marks and the one shown.</summary>
        internal void SyncFileTabs()
        {
            List<KnownFile> open = _files
                .Values.Where(f => f.Document != null)
                .OrderBy(f => f.OpenOrder)
                .ThenBy(f => f.Path, StringComparer.Ordinal)
                .ToList();
            var wanted = new List<FileTabViewModel>();

            if (_settings.StartTabShown)
            {
                _startTab = _startTab ?? new FileTabViewModel(null);
                _startTab.IsCurrent = _current == null;
                wanted.Add(_startTab);
            }

            foreach (KnownFile file in _tabOrder.Sync(open))
            {
                if (!_tabs.TryGetValue(file, out FileTabViewModel tab))
                {
                    _tabs[file] = tab = new FileTabViewModel(file);
                }

                tab.Path = file.Path;
                tab.Name = file.Info(_extensions)?.Label ?? file.Name;
                tab.IsModified = file.Document.IsModified;
                tab.IsReadOnly = file.Document.IsReadOnly;
                tab.IsCurrent = file == _current;
                wanted.Add(tab);
            }

            foreach (KnownFile gone in _tabs.Keys.Where(f => !open.Contains(f)).ToList())
            {
                _tabs.Remove(gone);
            }

            if (!wanted.SequenceEqual(FileTabs))
            {
                FileTabs.Clear();

                foreach (FileTabViewModel tab in wanted)
                {
                    FileTabs.Add(tab);
                }
            }
        }

        /// <summary>
        /// What hovering a tab shows. The pictures are drawn off the window's thread from a copy of the drawing and kept until
        /// the drawing changes; hovering changes nothing of the drawing and does not show it.
        /// </summary>
        /// <param name="tab">The tab.</param>
        /// <returns>The preview, or null for Start.</returns>
        public FileTabPreviewViewModel TabPreview(FileTabViewModel tab)
        {
            if (!(tab?.File is KnownFile file) || file.Document == null)
            {
                return null;
            }

            CadDocument document = file.Document;
            bool pictures = _settings.FileTabPreview;
            var spaces = TabSpaces(document).Select(s => new FileTabSpaceViewModel(s.Name)).ToList();

            if (pictures)
            {
                DrawTabPictures(document, spaces);
            }

            return new FileTabPreviewViewModel(document.HasFile ? document.FileName : tab.Name, pictures, spaces);
        }

        /// <summary>A click on a picture of the preview: the drawing shown on that space.</summary>
        /// <param name="tab">The tab.</param>
        /// <param name="space">The name of Model or a layout.</param>
        public void ActivateTabSpace(FileTabViewModel tab, string space)
        {
            ActivateTab(tab);

            if (_current != null && ReferenceEquals(tab?.File, _current))
            {
                SelectSpace(_current.Document.Spaces.FirstOrDefault(s => s.Name == space));
            }
        }

        /// <summary>The pictures being drawn for the last preview asked, which a test waits for.</summary>
        internal Task TabPicturesDrawn { get; private set; } = Task.CompletedTask;

        private sealed class TabPictures
        {
            public int Edits;

            // The drawing of the pictures under way, and the spaces of every preview that waits for it.
            public Task Drawing;
            public readonly List<FileTabSpaceViewModel> Waiting = new List<FileTabSpaceViewModel>();
            public readonly Dictionary<string, ImageSource> ByName = new Dictionary<string, ImageSource>();
        }

        private void DrawTabPictures(CadDocument document, IReadOnlyList<FileTabSpaceViewModel> spaces)
        {
            DxfDatabase database = document.Database;
            int edits = CadDocument.EditCountOf(database);
            TabPictures kept = _tabPictures.GetValue(document, _ => new TabPictures { Edits = edits });

            if (kept.Edits != edits)
            {
                kept = new TabPictures { Edits = edits };
                _tabPictures.Remove(document);
                _tabPictures.Add(document, kept);
            }

            var missing = new List<FileTabSpaceViewModel>();

            foreach (FileTabSpaceViewModel space in spaces)
            {
                if (kept.ByName.TryGetValue(space.Name, out ImageSource picture))
                {
                    space.Picture = picture;
                }
                else
                {
                    missing.Add(space);
                }
            }

            if (missing.Count == 0)
            {
                TabPicturesDrawn = Task.CompletedTask;
                return;
            }

            // A tab rested on again before its pictures are there waits for them: the drawing is not copied a second time.
            kept.Waiting.AddRange(missing);

            if (kept.Drawing != null)
            {
                TabPicturesDrawn = kept.Drawing;
                return;
            }

            string text = database.ToText();
            var fonts = document.Fonts;
            TaskScheduler window =
                System.Threading.SynchronizationContext.Current == null
                    ? TaskScheduler.Default
                    : TaskScheduler.FromCurrentSynchronizationContext();
            TabPicturesDrawn = kept.Drawing = Task.Run(() =>
                {
                    DxfDatabase copy = DxfDatabase.Parse(text);
                    return missing
                        .Select(s =>
                            s.Name == "Model"
                                ? CadStylePreview.Drawing(copy, fonts, PreviewWidth, PreviewHeight)
                                : CadStylePreview.Layout(copy, s.Name, fonts, PreviewWidth, PreviewHeight)
                        )
                        .ToList();
                })
                .ContinueWith(
                    done =>
                    {
                        kept.Drawing = null;

                        if (done.IsFaulted)
                        {
                            GeometryHelper.GeometryHelperLog.Debug(
                                "MainViewModel: a preview of a file tab was not drawn: "
                                    + done.Exception.GetBaseException()
                            );
                            kept.Waiting.Clear();
                            return;
                        }

                        for (int i = 0; i < missing.Count; i++)
                        {
                            kept.ByName[missing[i].Name] = done.Result[i];
                        }

                        foreach (FileTabSpaceViewModel space in kept.Waiting)
                        {
                            space.Picture = kept.ByName.TryGetValue(space.Name, out ImageSource drawn) ? drawn : null;
                        }

                        kept.Waiting.Clear();
                    },
                    window
                );
        }
    }
}
