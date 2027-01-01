using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows.Input;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// What the View ribbon tab shows of the drawing and the window, as AutoCAD 2021's: the UCS Icon toggle (lit while UCSICON is
    /// on), the named view box (Unsaved View, then the views of the space shown, a pick restoring one as -VIEW Restore does), New
    /// View and Viewport Configuration's Named button (the View Manager and the Viewports dialog opened on the page AutoCAD's
    /// button names) and the launcher of Interface (Options on Display). The tab binds them through
    /// <see cref="ViewRibbonViewModel.Model"/>.
    /// </summary>
    public sealed partial class MainViewModel
    {
        // The first item of the named view box, which no view of the drawing takes the place of.
        private static string UnsavedView => CadTexts.Get("ui.main.unsaved-view");

        private IReadOnlyList<string> _namedViewItems = new[] { UnsavedView };
        private string _selectedNamedView = UnsavedView;

        // What the window showed just after a view was picked: the box keeps its pick only while it still shows that. Null while
        // the pick is being made, and for Unsaved View.
        private ShownPlace? _pickedView;
        private CadDocument _namedViewsOf;
        private int _namedViewsAt = -1;
        private bool _namedViewsInModel;
        private bool _namedViewsBlockEditing;
        private bool _viewTabHooked;

        // What New View and Named leave to the dialog the command is about to show: the View Manager opened on New View, the
        // Viewports dialog opened on its Named Viewports tab. Set for the length of the command's start only.
        private bool _openNewViewFirst;
        private bool _openNamedViewports;

        private DelegateCommand _newViewCommand;
        private DelegateCommand _namedViewportsCommand;
        private DelegateCommand _viewportConfigurationCommand;
        private DelegateCommand _appearanceSettingsCommand;

        /// <summary>
        /// Gets or sets whether the UCS icon is shown, as UCSICON On and Off say: the UCS Icon toggle of View is lit while it is,
        /// and a press runs UCSICON with the other answer. False with no drawing open.
        /// </summary>
        public bool IsUcsIconOn
        {
            get
            {
                HookViewTab();
                return _current != null && _current.Document.Ucs.IconOn;
            }
            set
            {
                if (_current != null && value != IsUcsIconOn)
                {
                    StartCommandWithOption(value ? "UCSICON ON" : "UCSICON OFF");
                }
            }
        }

        /// <summary>
        /// Gets the items of the named view box: Unsaved View, then the names of the views of the space worked in, model views in
        /// model space and through a viewport of a layout, layout views on the paper, letters of either case alike, ties by
        /// ordinal order. Unsaved View alone with no drawing open or in the Block Editor.
        /// </summary>
        public IReadOnlyList<string> NamedViewItems
        {
            get
            {
                HookViewTab();
                ReadNamedViews(false);
                return _namedViewItems;
            }
        }

        /// <summary>
        /// Gets or sets the item of the named view box shown: Unsaved View until a view is picked. Setting a view's name restores it
        /// as -VIEW Restore does, so that the window, or the viewport worked through, shows what the view saved; Unsaved View, a name
        /// refused or not found, or a restore that leaves the view unchanged puts the box back on Unsaved View. A zoom, pan or undo
        /// that leaves another part of the drawing shown than the view picked, and leaving the viewport it was picked into, put the
        /// box back on Unsaved View, so that the same view can be picked again.
        /// </summary>
        public string SelectedNamedView
        {
            get => _selectedNamedView;
            set
            {
                HookViewTab();
                ReadNamedViews(false);
                string name = string.IsNullOrEmpty(value) || _current == null ? UnsavedView : value;
                _pickedView = null;

                if (!Set(ref _selectedNamedView, name) || name == UnsavedView)
                {
                    return;
                }

                ShownPlace before = ShownNow();
                StartCommand("-VIEW");
                Execute("R");
                FeedPromptAnswer(name);
                ShownPlace after = ShownNow();

                if (
                    _selectedNamedView != name
                    || IsCommandRunning
                    || Session?.LastOutcome != CadCommandOutcome.Completed
                    || before.Same(after)
                )
                {
                    _pickedView = null;
                    Set(ref _selectedNamedView, UnsavedView);
                    return;
                }

                _pickedView = after;
            }
        }

        /// <summary>
        /// Gets the command of New View on the View tab: VIEW started, the View Manager opening on its New View dialog, as
        /// AutoCAD's NEWVIEW does (the presenter has no command of that name). Its parameter is not read.
        /// </summary>
        public ICommand NewViewCommand
        {
            get
            {
                HookViewTab();
                return _newViewCommand
                    ?? (
                        _newViewCommand = new DelegateCommand(
                            _ =>
                            {
                                _openNewViewFirst = true;

                                try
                                {
                                    StartCommand("VIEW");
                                }
                                finally
                                {
                                    _openNewViewFirst = false;
                                }
                            },
                            _ => HasDocument
                        )
                    );
            }
        }

        /// <summary>Whether the Model Viewports commands may run: model space only, never on a layout tab or in the Block Editor.</summary>
        internal bool CanUseModelViewports => IsModelSpace && !IsBlockEditing;

        /// <summary>
        /// Gets the command of Named on the View tab: VPORTS started, the Viewports dialog opening on its Named Viewports tab.
        /// Its parameter is not read. It runs in model space only, outside the Block Editor, as AutoCAD's Named does: on a layout
        /// tab or in the Block Editor it cannot run.
        /// </summary>
        public ICommand NamedViewportsCommand
        {
            get
            {
                HookViewTab();
                return _namedViewportsCommand
                    ?? (
                        _namedViewportsCommand = new DelegateCommand(
                            _ =>
                            {
                                if (!CanUseModelViewports)
                                {
                                    return;
                                }

                                _openNamedViewports = true;

                                try
                                {
                                    StartCommand("VPORTS");
                                }
                                finally
                                {
                                    _openNamedViewports = false;
                                }
                            },
                            _ => CanUseModelViewports
                        )
                    );
            }
        }

        /// <summary>
        /// Gets the command of an item of the Viewport Configuration list, given its line, as "-VPORTS 3 Right": as AutoCAD 2021's
        /// ribbon macro <c>(ai_tiledvp 3 "_R")</c> does, it runs <c>-VPORTS SI</c> first, so that the configuration is made of the
        /// whole display and not of the current viewport, then the line, the two together one undo step. "-VPORTS SI",
        /// "-VPORTS 4Right" and "-VPORTS 4Left" are run as they are, as each of them begins with the whole display. It runs in
        /// model space only, outside the Block Editor, as AutoCAD's list does: on a layout tab or in the Block Editor it cannot run,
        /// and run all the same it starts nothing.
        /// </summary>
        public ICommand ViewportConfigurationCommand
        {
            get
            {
                HookViewTab();
                return _viewportConfigurationCommand
                    ?? (
                        _viewportConfigurationCommand = new DelegateCommand(
                            p => StartViewportConfiguration(p as string),
                            _ => CanUseModelViewports
                        )
                    );
            }
        }

        internal void StartViewportConfiguration(string line)
        {
            CadDocument document = Document;
            string[] words = (line ?? string.Empty).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);

            if (document == null || words.Length < 2 || !CanUseModelViewports)
            {
                return;
            }

            bool wholeAlready = words[1] == "SI" || words[1] == "4Right" || words[1] == "4Left";
            document.BeginGroup("VPORTS");

            try
            {
                if (!wholeAlready)
                {
                    StartCommandWithOption("-VPORTS SI");
                }

                StartCommandWithOption(line);
            }
            finally
            {
                document.EndGroup();
            }
        }

        /// <summary>Gets the command of the launcher of View > Interface: Options opened on the Display tab (by its old name, Appearance).</summary>
        public ICommand AppearanceSettingsCommand =>
            _appearanceSettingsCommand
            ?? (
                _appearanceSettingsCommand = new DelegateCommand(_ =>
                    RequestSettings("Appearance") // not translated: the name of a page of Options
                )
            );

        /// <summary>Starts following the window, once: the UCS icon and the views of the drawing change under commands typed too.</summary>
        private void HookViewTab()
        {
            if (!_viewTabHooked)
            {
                _viewTabHooked = true;
                PropertyChanged += OnViewTabPropertyChanged;
            }
        }

        private void OnViewTabPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(Revision))
            {
                Raise(nameof(IsUcsIconOn));
                ReadNamedViews(true);
                ForgetPickedViewIfMoved();
            }
            else if (e.PropertyName == nameof(IsModelSpace) || e.PropertyName == nameof(IsBlockEditing))
            {
                _namedViewportsCommand?.RaiseCanExecuteChanged();
                _viewportConfigurationCommand?.RaiseCanExecuteChanged();

                if (e.PropertyName == nameof(IsBlockEditing))
                {
                    ReadNamedViews(true);
                }
            }
            else if (e.PropertyName == nameof(IsWorkingInModel))
            {
                // MSPACE, PSPACE or another viewport worked through: the views listed and the one shown are others.
                ReadNamedViews(true);
                ForgetPickedViewIfMoved();
            }
            else if (e.PropertyName == nameof(HasDocument))
            {
                _newViewCommand?.RaiseCanExecuteChanged();
                _namedViewportsCommand?.RaiseCanExecuteChanged();
                _viewportConfigurationCommand?.RaiseCanExecuteChanged();
                Raise(nameof(IsUcsIconOn));
                ReadNamedViews(true);
            }
        }

        /// <summary>
        /// Puts the named view box back on Unsaved View where the view picked is no longer what is shown: another space or
        /// viewport, or a part of the drawing whose centre or size has moved by more than a hundred-thousandth of the larger side.
        /// A view the user has panned or zoomed is then picked again to restore it, which a box still on that view would not do.
        /// </summary>
        private void ForgetPickedViewIfMoved()
        {
            if (!_pickedView.HasValue || _selectedNamedView == UnsavedView || _pickedView.Value.Same(ShownNow()))
            {
                return;
            }

            _pickedView = null;
            _selectedNamedView = UnsavedView;
            Raise(nameof(SelectedNamedView));
        }

        /// <summary>Whether a box shows what another shows, within a hundred-thousandth of the larger side: a move under a pixel is none.</summary>
        private static bool SameBox(DisplayBox a, DisplayBox b)
        {
            double tolerance = Tolerance.Default.EqualVector * Math.Max(a.Width, a.Height);
            return Math.Abs(a.MinX - b.MinX) <= tolerance
                && Math.Abs(a.MinY - b.MinY) <= tolerance
                && Math.Abs(a.MaxX - b.MaxX) <= tolerance
                && Math.Abs(a.MaxY - b.MaxY) <= tolerance;
        }

        // What is shown of the space worked in: through a viewport what its frame shows of model space, else the window's view.
        private ShownPlace ShownNow()
        {
            DxfViewport through = Document?.ActiveViewport;

            if (through == null || !(through.Height > 0.0))
            {
                return new ShownPlace(Space, null, View?.VisibleBox, 0.0, GeoPoint3.Origin);
            }

            double wide = through.ViewHeight * through.Width / through.Height;
            GeoPoint2 center = through.ViewCenter;
            var box = new DisplayBox(
                center.X - wide / 2.0,
                center.Y - through.ViewHeight / 2.0,
                center.X + wide / 2.0,
                center.Y + through.ViewHeight / 2.0
            );
            return new ShownPlace(Space, through.Handle, box, through.TwistAngle, through.ViewTarget);
        }

        private readonly struct ShownPlace
        {
            private readonly CadSpace _space;
            private readonly string _viewport;
            private readonly DisplayBox? _box;
            private readonly double _twist;
            private readonly GeoPoint3 _target;

            public ShownPlace(CadSpace space, string viewport, DisplayBox? box, double twist, GeoPoint3 target)
            {
                _space = space;
                _viewport = viewport;
                _box = box;
                _twist = twist;
                _target = target;
            }

            // Whether both show the same: with no window to say what it shows, the space alone tells.
            public bool Same(ShownPlace other) =>
                ReferenceEquals(_space, other._space)
                && string.Equals(_viewport, other._viewport, StringComparison.Ordinal)
                && (!_box.HasValue || !other._box.HasValue || SameBox(_box.Value, other._box.Value))
                && Math.Abs(_twist - other._twist) <= Tolerance.Default.EqualVector
                && (_target - other._target).Length <= Tolerance.Default.EqualPoint;
        }

        /// <summary>
        /// Reads the names of the views again where the drawing, its edits or the space shown have changed since they were last read;
        /// a list that comes out the same is left as it is, so that an open box and its pick stay.
        /// </summary>
        /// <param name="raise">Whether to tell the box of a change; the first read of a binding does not need it.</param>
        private void ReadNamedViews(bool raise)
        {
            CadDocument document = Document;
            bool inModel = IsWorkingInModel;
            bool blockEditing = IsBlockEditing;

            if (
                ReferenceEquals(document, _namedViewsOf)
                && DrawingRevision == _namedViewsAt
                && inModel == _namedViewsInModel
                && blockEditing == _namedViewsBlockEditing
            )
            {
                return;
            }

            bool sameDocument = _namedViewsOf == null || ReferenceEquals(document, _namedViewsOf);
            _namedViewsOf = document;
            _namedViewsAt = DrawingRevision;
            _namedViewsInModel = inModel;
            _namedViewsBlockEditing = blockEditing;
            var names = new List<string>();

            if (document != null && !blockEditing)
            {
                foreach (DxfViewTableRecord view in document.Database.ViewTable)
                {
                    if (view.IsPaperspaceView == !inModel)
                    {
                        names.Add(view.Name);
                    }
                }

                names.Sort(
                    (a, b) =>
                    {
                        int order = StringComparer.OrdinalIgnoreCase.Compare(a, b);
                        return order != 0 ? order : string.CompareOrdinal(a, b);
                    }
                );
            }

            names.Insert(0, UnsavedView);

            if (!names.SequenceEqual(_namedViewItems, StringComparer.Ordinal))
            {
                _namedViewItems = names;

                if (raise)
                {
                    Raise(nameof(NamedViewItems));
                }
            }

            // Another drawing, or a view the drawing no longer has, leaves the box on Unsaved View.
            if (_selectedNamedView != UnsavedView && (!sameDocument || !names.Contains(_selectedNamedView)))
            {
                _pickedView = null;
                _selectedNamedView = UnsavedView;

                if (raise)
                {
                    Raise(nameof(SelectedNamedView));
                }
            }
        }
    }
}
