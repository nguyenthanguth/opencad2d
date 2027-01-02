using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Input;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Dcl;
using OpenCAD2D.Lisp;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The logic of the presenter's main window, with no window: the DRAWINGS list, the document and space shown with their
    /// view, the command line of each document (a <see cref="CadCommandSession"/>), the object snaps, the selection and what
    /// Properties says of it, the layers, undo, redo and saving, the cursor's coordinates and the status bar. A test opens a
    /// file, types commands, clicks points and reads the result here.
    /// </summary>
    /// <remarks>
    /// The list holds every file opened and the other DXF files of their folders, grouped by folder; a click selects a row,
    /// and a double click or Enter opens it or shows it again. Each space of each file keeps its own view, zoomed to the extents of the space the first time it is
    /// shown and refitted when the canvas changes size until the user zooms or pans. Commands come from
    /// <see cref="CadCommandRegistry.CreateDefault"/>, with two of the Layers panel added: LAYMCUR (Make Current) and LAYMCH
    /// (Match Layer). The status toggles drive <see cref="Snap"/>: OSNAP its object snaps, ORTHO, POLAR, and SNAP a grid of 10.
    /// </remarks>
    public sealed partial class MainViewModel : ObservableObject
    {
        /// <summary>The line the command line shows before anything has been written to it, where no extension offers a new document of its own (<see cref="NewDocumentOffer"/>).</summary>
        public static string NewDrawingWelcomeText => CadTexts.Get("ui.main.welcome-ctrl-o-opens-a-drawing");

        /// <summary>The label at the top left of the canvas in model space.</summary>
        public const string ModelViewportLabel = "[-][Top][2D Wireframe]";

        /// <summary>The label at the top left of each tile of model space while it is tiled, the current tile's included: every tile looks down on the plan.</summary>
        public const string TileViewportLabel = "[-][Top][2D Wireframe]";

        // The two labels above, one text, as the screen translates it.
        internal static readonly string ViewportText = CadTexts.Lasting(
            CadTexts.Join(
                CadTexts.Join("[-][", CadTexts.Get("ui.main.viewport-top"), "]["),
                CadTexts.Get("ui.new-view.2d-wireframe"),
                "]"
            )
        );

        private const int HistoryShown = 3;

        /// <summary>How many typed lines Up and Down recall: the last 500; an older one is let go, as a session of Remote or script lines would else keep every one it ever ran.</summary>
        internal const int RecallLinesMost = 500;

        private static readonly NumberFormatInfo Spaced = new NumberFormatInfo
        {
            NumberGroupSeparator = " ",
            NumberDecimalSeparator = ".",
        };
        private static readonly string[] ColorOptions =
        {
            "ByLayer",
            "ByBlock",
            CadTexts.Get("ui.main.red"),
            CadTexts.Get("ui.main.yellow"),
            CadTexts.Get("ui.main.green"),
            CadTexts.Get("ui.main.cyan"),
            CadTexts.Get("ui.main.blue"),
            CadTexts.Get("ui.main.magenta"),
            CadTexts.Get("ui.main.white"),
            SelectColorOption,
        };

        private static readonly string[] BackgroundColorOptions = new[] { CadTexts.Get("ui.main.none") }
            .Concat(ColorOptions)
            .ToArray();

        private static readonly string[] FillColorOptions = new[]
        {
            CadTexts.Get("ui.main.none"),
            CadTexts.Get("ui.main.background"),
        }
            .Concat(ColorOptions)
            .ToArray();

        private static readonly string[] WeightOptions =
        {
            "ByLayer",
            "ByBlock",
            CadTexts.Get("ui.main.default"),
            "0.00 mm",
            "0.05 mm",
            "0.09 mm",
            "0.13 mm",
            "0.15 mm",
            "0.18 mm",
            "0.20 mm",
            "0.25 mm",
            "0.30 mm",
            "0.35 mm",
            "0.40 mm",
            "0.50 mm",
            "0.53 mm",
            "0.60 mm",
            "0.70 mm",
            "0.80 mm",
            "0.90 mm",
            "1.00 mm",
            "1.06 mm",
            "1.20 mm",
            "1.40 mm",
            "1.58 mm",
            "2.00 mm",
            "2.11 mm",
        };

        private readonly Dictionary<string, KnownFile> _files = new Dictionary<string, KnownFile>(
            StringComparer.OrdinalIgnoreCase
        );
        private readonly List<string> _inputs = new List<string>();
        private readonly List<CadWorkspaceExtension> _extensions = new List<CadWorkspaceExtension>();

        // One for the run of the program: it remembers that acad.lsp was loaded, so that the second drawing opened does not load it again.
        private readonly LispStartup _lispStartup = new LispStartup();

        // Esc for a routine of AutoLISP that runs while the window's thread waits for it: the interpreter asks it, as a message cannot come.
        private readonly CadEscapePoll _escapePoll = new CadEscapePoll();

        private KnownFile _current;
        private int _revision;
        private int _openCount;

        // The folders to list once the DRAWINGS list is shown, in the order they were come upon.
        private readonly List<string> _foldersToList = new List<string>();
        private string _searchText = string.Empty;
        private bool _dxfOnly;
        private bool _ownOnly;
        private bool _outOfDateOnly;
        private CadWorkspaceExtension _selectedTab;
        private string _banner;
        private string _selectionLabel = string.Empty;
        private IReadOnlyList<string> _selectionKinds = Array.Empty<string>();
        private IReadOnlyList<CadSelectionKind> _kindRows = Array.Empty<CadSelectionKind>();
        private string _kindName;
        private string _kindSelection = string.Empty;
        private int _extensionCommits;
        private bool _propertiesAsked;
        private IReadOnlyList<PropertyGroupViewModel> _groups = Array.Empty<PropertyGroupViewModel>();
        private IReadOnlyList<CadLayerInfo> _layers = Array.Empty<CadLayerInfo>();
        private bool _replacingLayers;
        private string _commandText = string.Empty;
        private int _recall = -1;
        private string _cursorText = Coordinates(0.0, 0.0);
        private double _canvasWidth = 1000.0;
        private double _canvasHeight = 600.0;

        // The window's own handlers of the engine's events (its canvas, palettes and view models, all in this assembly) are not isolated as a plugin's are.
        static MainViewModel() => CadHandlerOwner.Register(typeof(MainViewModel).Assembly);

        /// <summary>Makes the view model with no drawing open.</summary>
        public MainViewModel()
        {
            ConnectHelpSite();
            CadUiLanguage.LanguageChanged += OnLanguageChanged;

            // Esc while a tool's overrule draws, on the window's thread.
            CadDrawOverrules.EscapeAsked = new CadEscapePoll().Pressed;
            Snap = new ObjectSnap(Tolerance.Default)
            {
                Modes = GlobalSettings.NewProfileSnaps,
                GridX = 10.0,
                GridY = 10.0,
                PolarAngle = Math.PI / 2.0,
            };
            // As AutoCAD 2021 starts: SNAPMODE 0 and ORTHOMODE 0, AUTOSNAP 63 (POLAR and OTRACK on), OSNAP on (OSMODE 4133). Ordered as AutoCAD 2021's tray Customization list (D-D11):
            // GRID, SNAP, DYN, ORTHO, POLAR, ISODRAFT, OTRACK, OSNAP, LWT, and hidden-by-default SC and QP.
            DynamicInput = new StatusToggleViewModel("DYN", _settings.DynamicInput);
            DynamicInput.PropertyChanged += OnDynamicInputChanged;
            Toggles = new ObservableCollection<StatusToggleViewModel>
            {
                new StatusToggleViewModel("GRID", false),
                new StatusToggleViewModel("SNAP", false),
                DynamicInput,
                new StatusToggleViewModel("ORTHO", false),
                new StatusToggleViewModel("POLAR", true),
                new StatusToggleViewModel("ISODRAFT", false),
                new StatusToggleViewModel("OTRACK", true),
                new StatusToggleViewModel("OSNAP", true),
                new StatusToggleViewModel("LWT", _settings.ShowLineWeights),
                new StatusToggleViewModel("TPY", _settings.TransparencyDisplay),
                new StatusToggleViewModel("SC", true),
                new StatusToggleViewModel("QP", false),
            };

            foreach (StatusToggleViewModel toggle in Toggles)
            {
                if (!ReferenceEquals(toggle, DynamicInput))
                {
                    toggle.PropertyChanged += OnToggleChanged;
                }
            }

            ApplyToggles();
            SyncStatusBarVisibility();
            StartWorkspaces();
            SyncFileTabs();
            PropertyChanged += OnInputSourceChanged;
            PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(HasDocument) || e.PropertyName == nameof(IsPropertiesPanelShown))
                {
                    Raise(nameof(IsPropertiesPanelVisible));
                }

                if (e.PropertyName == nameof(HasDocument))
                {
                    RaiseStatusBarVisibility();
                }

                if (e.PropertyName == nameof(Prompt))
                {
                    RefreshPromptRuns();
                }
            };
            StartLoadSecurity();
            StartLispEnvironment();
            ZoomExtentsCommand = new DelegateCommand(_ => ZoomExtentsFromButton());
            PanCommand = new DelegateCommand(_ => StartButtonCommand("PAN"));
            OpenCommand = new DelegateCommand(_ =>
            {
                CancelRunningCommand();
                OpenRequested?.Invoke(this, EventArgs.Empty);
            });
            // The button of the panel looks in the folders in the full view only; the open drawings view has nothing in them to look for.
            RefreshCommand = new DelegateCommand(_ =>
            {
                if (!_settings.DrawingsShowOpenOnly)
                {
                    Refresh();
                }
            });
            ActivateFileCommand = new DelegateCommand(p => Activate(p as FileRowViewModel));
            SelectSpaceCommand = new DelegateCommand(p => ClickSpaceTab(p as SpaceTabViewModel, false, false));
            StartCommandCommand = new DelegateCommand(
                p => StartButtonCommand(p as string),
                p => HasDocument || CanRunWithoutDocument(p as string)
            );
            UndoCommand = new DelegateCommand(_ => Undo(), _ => _current?.Document.HasStepsToUndo == true);
            RedoCommand = new DelegateCommand(_ => Redo(), _ => _current?.Document.HasStepsToRedo == true);
            SaveCommand = new DelegateCommand(_ => Save());
            LayerManagerCommand = new DelegateCommand(_ => ToggleLayerManagerFromRibbon());
            MakeCurrentCommand = new DelegateCommand(_ => StartCommand("LAYMCUR"));
            MatchLayerCommand = new DelegateCommand(_ => StartCommand("LAYMCH"));
            NewOfferedDocumentCommand = new DelegateCommand(
                _ => NewDocumentOffer?.Run(),
                _ => NewDocumentOffer != null
            );
            SelectTabCommand = new DelegateCommand(p => SelectedTab = p as CadWorkspaceExtension);

            // The runs of an MTEXT of several looks are put one after another as the canvas measures their letters.
            CadTrueTypeFonts.MeasureWidth = SkiaCanvasRenderer.MeasureWidth;
            CadTrueTypeFonts.FallbackFamily = SkiaCanvasRenderer.FallbackFamilyOf;
            CadTextInk.CanvasEm = SkiaCanvasRenderer.DrawnEm;
        }

        /// <summary>
        /// Gets what an extension offers as a new document of its own, beside NEW: the first offer of the extensions added, in
        /// the order they were added; null where none offers one, as in OpenCAD2D. With an offer the start screen and
        /// the New entry of the application menu show it and Ctrl+N runs it; without, Ctrl+N is QNEW.
        /// </summary>
        public CadNewDocumentOffer NewDocumentOffer =>
            _extensions.Select(e => e.NewDocumentOffer).FirstOrDefault(o => o != null);

        /// <summary>Gets whether an extension offers a new document (<see cref="NewDocumentOffer"/>).</summary>
        public bool HasNewDocumentOffer => NewDocumentOffer != null;

        /// <summary>Gets the line under the name of the app on the start screen.</summary>
        public string StartScreenText =>
            NewDocumentOffer?.StartScreenText ?? CadTexts.Get("ui.main.start-a-drawing-open-one-or");

        /// <summary>
        /// Ctrl+N: the new document an extension offers (<see cref="NewDocumentOffer"/>), else a new drawing from the default
        /// template of Global settings with no question, as QNEW. AutoCAD's own Ctrl+N is NEW, which shows Select Template; here
        /// that is Ctrl+Shift+N.
        /// </summary>
        public void NewByShortcut()
        {
            if (NewDocumentOffer != null)
            {
                NewOfferedDocumentCommand.Execute(null);
            }
            else
            {
                NewDrawing();
            }
        }

        /// <summary>Gets the extensions added, in the order they were added; their ribbon tabs follow Home in that order.</summary>
        /// <remarks>Each read gives a new list, so that a window bound to it before an extension was added shows its tab.</remarks>
        public IReadOnlyList<CadWorkspaceExtension> Extensions => _extensions.ToList().AsReadOnly();

        /// <summary>
        /// Gets the buttons added to the header of the DRAWINGS list: those of the plugins loaded first (in the order they were
        /// loaded, <see cref="OpenCAD2D.Plugins.CadPluginHost.AddDrawingsButton"/>), then the extensions', those of the first extension added first.
        /// Each extension is asked for them as it is added; each read gives a new list.
        /// </summary>
        public IReadOnlyList<CadExtensionButton> FileListButtons =>
            PluginFileListButtons()
                .Concat(_extensions.SelectMany(e => e.FileListButtons ?? Array.Empty<CadExtensionButton>()))
                .ToList()
                .AsReadOnly();

        /// <summary>Gets or sets the extension whose ribbon tab is shown; null for Home. A tab hidden while shown gives Home back.</summary>
        public CadWorkspaceExtension SelectedTab
        {
            get => _selectedTab;
            set
            {
                if (
                    value != null
                    && ((!_extensions.Contains(value) && !_builtInTabs.Contains(value)) || !value.IsTabVisible)
                )
                {
                    value = null;
                }

                if (Set(ref _selectedTab, value))
                {
                    foreach (CadWorkspaceExtension extension in _extensions.Concat(_builtInTabs))
                    {
                        extension.IsTabSelected = extension == value;
                    }

                    Raise(nameof(IsHomeTabSelected));
                }
            }
        }

        /// <summary>Gets whether the ribbon shows Home.</summary>
        public bool IsHomeTabSelected => _selectedTab == null;

        /// <summary>Gets the text of the banner on top of Properties, from an extension that owns the selection; null for none.</summary>
        public string PropertiesBanner
        {
            get => _banner;
            private set
            {
                if (Set(ref _banner, value))
                {
                    Raise(nameof(HasPropertiesBanner));
                }
            }
        }

        /// <summary>Gets whether Properties shows a banner.</summary>
        public bool HasPropertiesBanner => !string.IsNullOrEmpty(_banner);

        /// <summary>Gets the command that runs <see cref="NewDocumentOffer"/> (Ctrl+N, the start screen's button, the New entry of the application menu).</summary>
        public ICommand NewOfferedDocumentCommand { get; }

        /// <summary>Gets the command that shows a ribbon tab, given its extension; null for Home.</summary>
        public ICommand SelectTabCommand { get; }

        /// <summary>
        /// Adds an extension: its commands go into the command line of every document, open or opened later, and its ribbon tab,
        /// file words, Properties rows and status text show from then on.
        /// </summary>
        /// <param name="extension">The extension.</param>
        /// <exception cref="ArgumentNullException">Thrown when the extension is null.</exception>
        public void AddExtension(CadWorkspaceExtension extension)
        {
            if (extension == null)
            {
                throw new ArgumentNullException(nameof(extension));
            }

            if (_extensions.Contains(extension))
            {
                return;
            }

            _extensions.Add(extension);
            extension.PropertyChanged += OnExtensionChanged;

            foreach (KnownFile file in _files.Values.Where(f => f.Session != null))
            {
                extension.AddCommands(file.Session.Registry);
            }

            ((DelegateCommand)NewOfferedDocumentCommand).RaiseCanExecuteChanged();
            Raise(nameof(NewDocumentOffer));
            Raise(nameof(HasNewDocumentOffer));
            Raise(nameof(StartScreenText));
            Raise(nameof(RecentHistory));
            Raise(nameof(Extensions));
            Raise(nameof(FileListButtons));
            RaiseSidePanel();
            RefreshFromExtensions();
        }

        /// <summary>
        /// Reads again what the extensions say of the files, the selection and the status, as after one of their documents
        /// changed state (made again, found out of date).
        /// </summary>
        public void RefreshFromExtensions()
        {
            RebuildRows();
            UpdateProperties();
            RaiseModified();
        }

        /// <summary>Raised when the user asks to open a file, by the Open button of the list or of the start screen; the window shows its dialog.</summary>
        public event EventHandler OpenRequested;

        /// <summary>Raised when a drawing with no file of its own is saved; the window asks where, then calls <see cref="SaveAs(string, string)"/>.</summary>
        public event EventHandler SaveAsRequested;

        /// <summary>Raised by the ribbon's Layer Properties and by LAYER; the window shows the Layer manager over <see cref="CreateLayerManager"/>.</summary>
        public event EventHandler LayerManagerRequested;

        /// <summary>Raised by PROPERTIES; the window shows the Properties panel.</summary>
        public event EventHandler PropertiesRequested;

        /// <summary>Raised when the set of open documents changes (opened, created, reloaded, closed).</summary>
        internal event EventHandler OpenDocumentsChanged;

        private void RaiseOpenDocumentsChanged() => OpenDocumentsChanged?.Invoke(this, EventArgs.Empty);

        /// <summary>Gets the rows of the DRAWINGS list as filtered: folder headers and files; none while the list is closed (<see cref="IsFileListShown"/>).</summary>
        public ObservableCollection<FileRowViewModel> FileRows { get; } = new ObservableCollection<FileRowViewModel>();

        /// <summary>Gets or sets the text the list is filtered by: the files whose name holds it, in either case.</summary>
        public string SearchText
        {
            get => _searchText;
            set
            {
                if (Set(ref _searchText, value ?? string.Empty))
                {
                    RebuildRows();
                }
            }
        }

        /// <summary>Gets or sets whether the list shows every file (the chip All).</summary>
        public bool FilterAll
        {
            get => !_dxfOnly && !_ownOnly && !_outOfDateOnly;
            set => SetFilter(false, false, false);
        }

        /// <summary>Gets or sets whether the list shows the drawing files only, DWG and DXF (the chip DXF), not those an extension describes.</summary>
        public bool FilterDxf
        {
            get => _dxfOnly;
            set => SetFilter(value, false, false);
        }

        /// <summary>Gets or sets whether the list shows only the files an extension describes (the chip of its <see cref="CadWorkspaceExtension.FileKindName"/>).</summary>
        public bool FilterOwn
        {
            get => _ownOnly;
            set => SetFilter(false, value, false);
        }

        /// <summary>Gets or sets whether the list shows only the files an extension says are out of date (the chip "Out of date").</summary>
        public bool FilterOutOfDate
        {
            get => _outOfDateOnly;
            set => SetFilter(false, false, value);
        }

        /// <summary>
        /// Gets or sets whether the DRAWINGS list shows only the drawings open in the app (the button left of Open): each once,
        /// under the folder it was opened from, the folders in the order their first drawing was opened and the drawings in the
        /// order they were opened, a drawing never saved under "Not saved". Off, the list shows every DWG and DXF file of the
        /// folders it knows. Kept in the global settings (<see cref="GlobalSettings.DrawingsShowOpenOnly"/>), which are saved at once.
        /// </summary>
        public bool DrawingsShowOpenOnly
        {
            get => _settings.DrawingsShowOpenOnly;
            set
            {
                if (value == _settings.DrawingsShowOpenOnly)
                {
                    return;
                }

                ChangeSettings(
                    s => s.DrawingsShowOpenOnly = value,
                    CadTexts.Get("ui.main.the-drawings-list-was-set-to")
                );
                RaiseDrawingsView();
            }
        }

        /// <summary>Gets what a click on the button of <see cref="DrawingsShowOpenOnly"/> does now: "Show open drawings only", or "Show every file of the folder" while it is on.</summary>
        public string DrawingsShowOpenOnlyToolTip =>
            _settings.DrawingsShowOpenOnly
                ? CadTexts.Get("ui.main.tip.show-every-file-of-the-folder")
                : CadTexts.Get("ui.main.tip.show-open-drawings-only");

        /// <summary>Gets the text of the chip All, with the number of files: "All 3". With open drawings only, the number of them.</summary>
        public string AllChipText => CadTexts.Format("ui.main.all", Count(Shown().Count()));

        /// <summary>
        /// Gets the text of the chip of plain drawings, with the number of DWG and DXF files no extension describes: "DWG/DXF 3".
        /// With open drawings only, the number of them, and the chip names the kind where all are of one: "DWG 2".
        /// </summary>
        public string DxfChipText
        {
            get
            {
                List<KnownFile> plain = Shown().Where(f => f.IsDxf && f.Info(_extensions) == null).ToList();
                string kinds = string.Join(
                    "/",
                    _settings.DrawingsShowOpenOnly && plain.Count > 0
                        ? plain.Select(f => f.Kind).Distinct().OrderBy(k => k, StringComparer.Ordinal)
                        : new[] { "DWG", "DXF" }
                );
                return kinds + " " + Count(plain.Count);
            }
        }

        /// <summary>Gets whether an extension is added that names its files, so that its chips show.</summary>
        public bool HasOwnFiles => _extensions.Any(e => !string.IsNullOrEmpty(e.FileKindName));

        /// <summary>Gets the text of the chip of the files extensions describe, with their number: "Plans from surveys 4".</summary>
        public string OwnChipText =>
            (_extensions.Select(e => e.FileKindName).FirstOrDefault(n => !string.IsNullOrEmpty(n)) ?? "Other")
            + " "
            + Count(Shown(_files.Values).Count(f => f.Info(_extensions) != null));

        /// <summary>Gets the text of the chip of the files out of date, with their number: "Out of date 1".</summary>
        public string OutOfDateChipText =>
            CadTexts.Format(
                "ui.main.out-of-date",
                Count(Shown(_files.Values).Count(f => f.Info(_extensions)?.State == CadFileState.OutOfDate))
            );

        /// <summary>Gets whether a drawing is shown; false on the start screen.</summary>
        public bool HasDocument => _current != null;

        /// <summary>
        /// Gets or sets whether the Properties panel is currently shown in the workspace: false while no drawing is open
        /// (as AutoCAD hides palettes on its Start tab), and <see cref="IsPropertiesPanelShown"/> when a drawing is open.
        /// Setting it while a drawing is open sets <see cref="IsPropertiesPanelShown"/>.
        /// </summary>
        public bool IsPropertiesPanelVisible
        {
            get => HasDocument && IsPropertiesPanelShown;
            set
            {
                if (HasDocument)
                {
                    IsPropertiesPanelShown = value;
                }
            }
        }

        /// <summary>
        /// Gets whether the drawing shown has a reference open for editing in place (REFEDIT, until REFCLOSE); the ribbon shows its
        /// Edit Reference panel while it does. Raised when an edit opens or closes and when another drawing is shown; false on the
        /// start screen.
        /// </summary>
        public bool IsRefEditOpen => _current?.Document?.RefEdit != null;

        /// <summary>Gets the document shown; null on the start screen.</summary>
        public CadDocument Document => _current?.Document;

        /// <summary>Gets the command line of the document shown; null on the start screen.</summary>
        public CadCommandSession Session => _current?.Session;

        /// <summary>Gets the object snaps, ortho, polar and grid snap points are taken through, which the status toggles set.</summary>
        public ObjectSnap Snap { get; }

        /// <summary>Gets the space shown.</summary>
        public CadSpace Space => _current?.Document.CurrentSpace;

        /// <summary>Gets the view of the space shown, in the canvas's device pixels.</summary>
        public CadView View => _current?.ViewOf(_current.Document.CurrentSpace, _canvasWidth, _canvasHeight).View;

        /// <summary>Gets a number that changes whenever the canvas must draw again: the view or the drawing changed.</summary>
        public int Revision
        {
            get => _revision;
            private set => Set(ref _revision, value);
        }

        /// <summary>Gets a number that changes whenever the drawing itself does (an edit, an undo, a redo, a regeneration), not when only a view changes; the other tiles of model space are drawn again by it.</summary>
        internal int DrawingRevision { get; private set; }

        /// <summary>Gets the text of the title bar: the file, "*" when it has unsaved changes, the layout shown after it.</summary>
        public string Title
        {
            get
            {
                if (_current == null)
                {
                    return string.Empty;
                }

                string named =
                    _settings.ShowFullPathInTitle
                    && _current.Document.HasFile
                    && System.IO.Path.IsPathRooted(_current.Document.FileName)
                        ? _current.Document.FileName
                        : _current.Document.Title;
                string title = _current.Info(_extensions)?.Title ?? named;

                if (_current.Document.IsReadOnly)
                {
                    title = CadTexts.Join(title, CadTexts.Get("ui.main.read-only-of-title"));
                }

                title = HasUnsavedChanges ? CadTexts.Join(title, "*") : title;
                CadSpace space = Space;
                return space == null || space.IsModel ? title : title + " · " + space.Name;
            }
        }

        /// <summary>Gets the tabs under the canvas: Model and each layout.</summary>
        public ObservableCollection<SpaceTabViewModel> SpaceTabs { get; } =
            new ObservableCollection<SpaceTabViewModel>();

        /// <summary>Gets whether model space is shown.</summary>
        public bool IsModelSpace => Space?.IsModel ?? false;

        /// <summary>Gets MODEL or PAPER, as the status bar shows: MODEL on the Model tab and through a viewport of a layout; empty with no drawing.</summary>
        public string SpaceLabel =>
            _current == null ? string.Empty
            : IsWorkingInModel ? "MODEL"
            : "PAPER";

        /// <summary>
        /// Gets the label at the top left of the canvas: <see cref="ModelViewportLabel"/> in model space, <see cref="TileViewportLabel"/>
        /// while model space is tiled, whichever tile is current, and empty in a layout.
        /// </summary>
        public string ViewportLabel =>
            Document?.BlockEditor is CadBlockEditor editor
                ? CadTexts.Format("ui.main.block-editor-2d-wireframe", editor.Name)
            : IsModelSpace ? ViewportText
            : string.Empty;

        /// <summary>Gets the text of the selection box of Properties: "No selection", "Line (1)", "Circle (2)".</summary>
        public string SelectionLabel
        {
            get => _selectionLabel;
            private set
            {
                if (Set(ref _selectionLabel, value))
                {
                    Raise(nameof(SelectedKind));
                }
            }
        }

        /// <summary>
        /// Gets the rows the selection box of Properties drops down, as <see cref="CadProperties.Kinds"/> words them: "All (7)", then
        /// one for each kind of object selected with its count ("MText (5)", "OLE Object (2)"); one row, the box's own text, where
        /// there is one kind or no selection.
        /// </summary>
        public IReadOnlyList<string> SelectionKinds
        {
            get => _selectionKinds;
            private set => Set(ref _selectionKinds, value);
        }

        /// <summary>
        /// Gets or sets the row of <see cref="SelectionKinds"/> chosen, the same text as <see cref="SelectionLabel"/>. Choosing a kind
        /// shows the properties of its objects alone, as though only they were selected, and the rows edit only them, while the
        /// selection of the drawing stays whole; "All" returns to the common properties. Another selection returns the box to All.
        /// A text that is not a row is ignored.
        /// </summary>
        public string SelectedKind
        {
            get => _selectionLabel;
            set
            {
                CadSelectionKind row = _kindRows.FirstOrDefault(k =>
                    string.Equals(k.Label, value, StringComparison.Ordinal)
                );

                if (row != null && row.Name != _kindName)
                {
                    _kindName = row.Name;
                    UpdateProperties();
                }
            }
        }

        /// <summary>Gets the groups of rows Properties shows, their values edited in place.</summary>
        public IReadOnlyList<PropertyGroupViewModel> PropertyGroups
        {
            get => _groups;
            private set => Set(ref _groups, value);
        }

        /// <summary>Gets the layers of the drawing shown, by name.</summary>
        public IReadOnlyList<CadLayerInfo> Layers
        {
            get => _layers;
            private set
            {
                // The layer box, its list replaced, clears its selection and pushes null into CurrentLayer; WPF then reads
                // CurrentLayer again and hands the box a layer in the middle of its own reset, which leaves it blank. Reading
                // null while the list is replaced leaves the box to the PropertyChanged of CurrentLayer the callers raise after.
                _replacingLayers = true;

                try
                {
                    Set(ref _layers, value);
                }
                finally
                {
                    _replacingLayers = false;
                }

                // The layers changed with a table edit, an undo or another drawing shown; the Layer State box follows.
                RaiseLayerStates();
            }
        }

        /// <summary>
        /// Gets or sets the layer the layer box of the ribbon shows. With nothing selected it is the current layer, and setting
        /// one makes it current (a frozen layer is refused, said on the command line); with objects selected it is theirs, null
        /// where they differ, and setting one moves them to it as one undo step, the current layer staying.
        /// </summary>
        public CadLayerInfo CurrentLayer
        {
            get
            {
                if (_current == null || _replacingLayers)
                {
                    return null;
                }

                string name = SelectedGeneral()?.Layer ?? _current.Document.Database.Clayer;
                return _layers.FirstOrDefault(l => string.Equals(l.Name, name, StringComparison.OrdinalIgnoreCase));
            }
            set
            {
                if (_current == null || value == null || ReferenceEquals(value, CurrentLayer))
                {
                    return;
                }

                CadEditResult result = SelectedHandles() is List<string> selected
                    ? SetOnOpenLayers(selected, CadTexts.Get("ui.main.layer"), value.Name)
                    : _current.Document.TellingVariables(() =>
                        CadLayerEditor.SetCurrent(_current.Document, value.Name)
                    );

                if (!result.Succeeded)
                {
                    Say(result.Message);
                }

                Raise(nameof(CurrentLayer));
            }
        }

        private readonly CommandHistoryLines _history = new CommandHistoryLines();

        // The drawing whose lines History holds.
        private KnownFile _historyOf;

        // What was said while no drawing was shown, for the next one shown to keep above its own lines.
        private readonly List<string> _saidWithNone = new List<string>();
        private int _deferHistory;
        private bool _historyDirty;

        /// <summary>
        /// Gets every line the command line of the drawing shown has written, the oldest first: the last
        /// <see cref="GlobalSettings.CommandHistoryLinesKept"/> of them (400 by default, as AutoCAD 2021 keeps), the oldest
        /// taken off at the top as the new ones come, in one event for a run of them.
        /// </summary>
        public ObservableCollection<string> History => _history;

        /// <summary>Takes the oldest lines off the history that are past the number the settings keep.</summary>
        private void TrimHistory()
        {
            // Twice the lines kept, for those of other drawings written meanwhile: a change of language shows them all.
            CadTexts.LinesHeld = 2 * _settings.CommandHistoryLinesKept;
            _history.RemoveFirst(_history.Count - _settings.CommandHistoryLinesKept);
        }

        /// <summary>
        /// Gets how many lines have been added to <see cref="History"/> since the view model was made, those taken off the top
        /// counted too and those taken back off the end (the echo lines CMDECHO 0 hides, once the window has copied them)
        /// subtracted: a net count. A mark to find the lines written since by (<see cref="HistorySince"/>), where a count of the
        /// lines in <see cref="History"/> stands still once the cap is reached.
        /// </summary>
        internal long HistoryAdded { get; private set; }

        // Every line added to History, of whichever drawing, the last of them: History holds those of the drawing shown alone.
        private readonly List<string> _said = new List<string>();

        private void Log(IEnumerable<string> lines)
        {
            _said.AddRange(lines);
            _said.RemoveRange(0, Math.Max(0, _said.Count - _settings.CommandHistoryLinesKept));
        }

        /// <summary>
        /// Gives the lines written since a mark taken from <see cref="HistoryAdded"/>, in whichever drawing they were written, the
        /// oldest first, those past the number the history keeps left out.
        /// </summary>
        /// <param name="mark">The value of <see cref="HistoryAdded"/> before.</param>
        /// <returns>The lines.</returns>
        internal IEnumerable<string> HistorySince(long mark) =>
            _said.Skip(Math.Max(0, _said.Count - (int)Math.Min(HistoryAdded - mark, int.MaxValue)));

        /// <summary>
        /// Gets the last three lines of <see cref="History"/>; before any, the welcome line of <see cref="NewDocumentOffer"/>
        /// where an extension offers one and <see cref="NewDrawingWelcomeText"/> where none does. The command line shows
        /// as many lines as <see cref="GlobalSettings.CommandLineHistoryLines"/> says, and takes only the welcome line from here.
        /// </summary>
        public IReadOnlyList<string> RecentHistory =>
            History.Count == 0
                ? new[] { NewDocumentOffer?.WelcomeText ?? NewDrawingWelcomeText }
                : History.Skip(Math.Max(0, History.Count - HistoryShown)).ToList();

        // The words this model put together are asked for again; those of XAML follow by themselves.
        private void OnLanguageChanged(object sender, EventArgs e)
        {
            Raise(nameof(Prompt));
            Raise(nameof(DynamicInputPrompt));
        }

        /// <summary>
        /// Gets the prompt of the command running, empty with none, on one line: a prompt AutoCAD breaks in two ("Specify dimension
        /// line location or" and "[Mtext/Text/Angle/Horizontal/Vertical/Rotated]:") is broken in the history only, where the
        /// answer is written; the space a line is wrapped at (TRIM's " [cuTting edges/...]:") joins the two with one space.
        /// </summary>
        public string Prompt =>
            CadUiLanguage.Show(Session?.PromptText ?? string.Empty).Replace("\n ", " ").Replace('\n', ' ');

        /// <summary>Gets whether a command is running.</summary>
        public bool IsCommandRunning => Session?.IsRunning ?? false;

        /// <summary>
        /// Gets whether the prompt waiting takes text with spaces in it, so that Space types a space rather than ending the
        /// line: a prompt for text (<see cref="CadPrompt.TakesSpaces"/>, which <c>getstring</c> without its first argument is
        /// not: there Space ends the text as Enter does), and a line of AutoLISP, typed starting with <c>(</c> or <c>!</c> or
        /// waiting for its closing parenthesis.
        /// </summary>
        public bool PromptTakesSpaces =>
            (Session?.Prompt?.TakesSpaces ?? false) || (Session?.IsLispInput(CommandText) ?? false);

        /// <summary>Gets or sets the text typed in the command line; emptied, it closes the AutoComplete list.</summary>
        public string CommandText
        {
            get => _commandText;
            set
            {
                if (!Set(ref _commandText, value ?? string.Empty))
                {
                    return;
                }

                // Changed, the text is no longer the one a field refused.
                _refusedText = null;

                // With the AutoComplete list open it follows what is typed at once; emptied, it closes.
                if (_commandText.Length == 0)
                {
                    CloseSuggestions();
                }
                else if (IsSuggestionListOpen)
                {
                    ShowSuggestions();
                }
            }
        }

        /// <summary>Gets the coordinates of the cursor as the status bar shows them: "X 1 234.50   Y 567.80".</summary>
        public string CursorText
        {
            get => _cursorText;
            private set => Set(ref _cursorText, value);
        }

        /// <summary>Gets whether the canvas shows its dot grid (GRID, F7): in a layout's paper space the layout's own, in model space the drawing's.</summary>
        public bool GridOn => Toggles.First(t => t.Name == "GRID").IsOn;

        /// <summary>Gets the toggles of the status bar: GRID, SNAP, ORTHO, POLAR, OTRACK and OSNAP.</summary>
        public ObservableCollection<StatusToggleViewModel> Toggles { get; }

        /// <summary>Gets whether the drawing has been changed since it was opened or last saved (stays true after U back to the saved point, as AutoCAD's DBMOD).</summary>
        public bool HasUnsavedChanges => _current?.Document.IsModified ?? false;

        /// <summary>
        /// Gets the state text of the status bar: "Saved" or "Unsaved changes", or what an extension says of a document of its
        /// own; empty with no drawing.
        /// </summary>
        public string StatusText =>
            _current == null
                ? string.Empty
                : BlockEditorStatus
                    ?? _current.Info(_extensions)?.StatusText
                    ?? (HasUnsavedChanges ? CadTexts.Get("ui.main.unsaved-changes") : CadTexts.Get("ui.main.saved"));

        /// <summary>Gets a second state text an extension gives for a document of its own, drawn as a warning; empty for none.</summary>
        public string StatusNote => _current?.Info(_extensions)?.StatusNote ?? string.Empty;

        /// <summary>Gets the command that zooms to the extents of the space shown (the ribbon's Zoom Extents).</summary>
        public ICommand ZoomExtentsCommand { get; }

        /// <summary>Gets the command that runs PAN (the ribbon's Pan).</summary>
        public ICommand PanCommand { get; }

        /// <summary>Gets the command that asks the window to show its Open dialog.</summary>
        public ICommand OpenCommand { get; }

        /// <summary>Gets the command that looks again for the DXF files of the folders listed.</summary>
        public ICommand RefreshCommand { get; }

        /// <summary>Gets the command that opens or shows the file of a row of the list, given the row.</summary>
        public ICommand ActivateFileCommand { get; }

        /// <summary>Gets the command that shows the space of a tab, given the tab.</summary>
        public ICommand SelectSpaceCommand { get; }

        /// <summary>Gets the command that starts a command of the session by its name, given the name: the ribbon's buttons.</summary>
        public ICommand StartCommandCommand { get; }

        /// <summary>Gets the command that undoes the last step (Ctrl+Z).</summary>
        public ICommand UndoCommand { get; }

        /// <summary>Gets the command that redoes the step undone last (Ctrl+Y).</summary>
        public ICommand RedoCommand { get; }

        /// <summary>Gets the command that saves the drawing (Ctrl+S).</summary>
        public ICommand SaveCommand { get; }

        /// <summary>Gets the command that runs LAYER, which shows the Layer manager (the ribbon's Layer Properties).</summary>
        public ICommand LayerManagerCommand { get; }

        /// <summary>Gets the command that makes the layer of a selected object current (Make Current, LAYMCUR).</summary>
        public ICommand MakeCurrentCommand { get; }

        /// <summary>Gets the command that moves objects to the layer of another (Match Layer, LAYMCH).</summary>
        public ICommand MatchLayerCommand { get; }

        /// <summary>
        /// Opens a DWG or DXF file, or shows it again where it is open already: opened from it, or shown under a key of its own
        /// and saved to it, as an extension's drawing just made is. A DWG is read as <see cref="CadDocument.Open(string)"/>
        /// reads it and saved back as a DWG. It lists the other DWG and DXF files of its folder. A file that
        /// cannot be read leaves the drawing shown as it was and says why on the command line. Each extension is told of the
        /// document before it is shown (<see cref="CadWorkspaceExtension.DocumentOpened"/>). Where
        /// <see cref="OpensInBackground"/> is set, a file not open yet is opened as <see cref="OpenAsync(string)"/> opens it.
        /// </summary>
        /// <param name="path">The path of the file.</param>
        /// <returns>True when the file is shown, or, opened in the background, when its opening has started or waits its turn.</returns>
        public bool Open(string path) => Open(path, OpensInBackground, out _);

        /// <summary>
        /// <see cref="Open(string)"/>, a file not open yet read and drawn in the background or at once; the opening in the
        /// background it started or joined, null for none.
        /// </summary>
        private bool Open(string path, bool inBackground, out Opening opening, bool readOnly = false)
        {
            opening = null;

            if (string.IsNullOrWhiteSpace(path))
            {
                return false;
            }

            string full;

            try
            {
                full = System.IO.Path.GetFullPath(path);
            }
            catch (Exception ex)
                when (ex is ArgumentException || ex is NotSupportedException || ex is PathTooLongException)
            {
                Say(CadTexts.Format("ui.main.cannot-open", path, ex.Message));
                return false;
            }

            // Looking for the file among those open, or reading it, waits some 20 seconds for a share that is gone.
            string silent = CadShareProbe.Shared.Silence(full);

            if (silent != null)
            {
                Say(CadTexts.Format("ui.main.cannot-open", full, silent));
                return false;
            }

            KnownFile open = FindOpen(full, out KnownFile known);

            if (open != null)
            {
                // Dropped with others opening: shown in its turn, so that the last of the drop is the one shown at the end.
                if (inBackground && _opening != null)
                {
                    return StartOpening(full, out opening, readOnly);
                }

                Show(open);
                NoteRecentFile(full);
                return true;
            }

            if (inBackground)
            {
                return StartOpening(full, out opening, readOnly);
            }

            // The same file opening in the background: its hold is this window's own, and is taken over.
            if (_opening != null && SamePath(_opening.Path, full))
            {
                _opening.Supersede();
            }

            // Held before it is read, so that no other takes or writes it meanwhile.
            CadDrawingLock held = null;
            string taken = null;

            if (LocksFiles && !readOnly)
            {
                held = CadDrawingLock.TryTake(full, out taken);
            }

            if (taken != null)
            {
                if (!ReadOnlyWanted(taken))
                {
                    return false;
                }

                readOnly = true;
            }

            CadDocument document = null;
            bool shown = false;

            try
            {
                try
                {
                    document = CadDocument.Open(full);
                }
                catch (Exception ex) when (!(ex is OutOfMemoryException))
                {
                    // Let go before the recovery reads it and shows what it saves.
                    held?.Dispose();
                    held = null;
                    return OpenRecovered(full, ex, unasked: _openUnasked);
                }

                if (readOnly)
                {
                    document.OpenedReadOnly(taken);
                }
                else if (LocksFiles)
                {
                    document.LockFile(held);
                    held = null;
                }

                foreach (CadWorkspaceExtension extension in _extensions)
                {
                    extension.DocumentOpened(document);
                }

                shown = ShowOpened(full, known, document, null);
                return shown;
            }
            finally
            {
                held?.Dispose();

                if (!shown)
                {
                    document?.UnlockFile();
                }
            }
        }

        /// <summary>
        /// The entry of a file that is open already: opened from it, or, as an extension's drawing just made is, shown under a
        /// key of its own and saved to it. Null for none; <paramref name="known"/> is the entry listed under the file, if any.
        /// </summary>
        private KnownFile FindOpen(string full, out KnownFile known)
        {
            if (_files.TryGetValue(full, out known) && known.Document != null)
            {
                return known;
            }

            return _files
                .Values.Where(f =>
                    f.Document != null && (SamePath(f.Path, full) || SamePath(f.Document.FileName, full))
                )
                .OrderBy(f => f.Path, StringComparer.OrdinalIgnoreCase)
                .ThenBy(f => f.Path, StringComparer.Ordinal)
                .FirstOrDefault();
        }

        /// <summary>
        /// Shows a document just opened from a file, its extensions told already: listed under the file, its folder's files
        /// listed, the lines its fonts said while it was drawn on a worker thread written, then the line that it is open.
        /// </summary>
        private bool ShowOpened(string full, KnownFile known, CadDocument document, IReadOnlyList<string> said)
        {
            // Held already, but for a hold that could not be had before the read or was taken over meanwhile.
            HoldOrReadOnly(document);
            known = known ?? new KnownFile(full, System.IO.Path.GetDirectoryName(full));
            Attach(known, document);
            _files[full] = known;
            NoteCreated(document);
            ListFolder(known.Folder);
            Show(known);
            RaiseCreatedIfPending(document);
            RaiseOpenDocumentsChanged();

            foreach (string line in said ?? Array.Empty<string>())
            {
                Say(line);
            }

            Say(
                CadTexts.Format(
                    "ui.main.opened-entities-layers",
                    document.Title,
                    Count(document.EntityCount),
                    Count(document.Layers.Count)
                )
            );
            SayReadLosses(document);
            SayOpenedReadOnly(document.ReadOnlyReason);
            NoteRecentFile(full);
            LocateSheetSetOf(known);
            OfferMissingFonts(document);
            return true;
        }

        /// <summary>Says what of a drawing's file could not be read, after the line that it is open.</summary>
        private void SayReadLosses(CadDocument document)
        {
            foreach (string line in document.ReadLosses)
            {
                Say(line);
            }
        }

        /// <summary>Whether a document's file name refers to the same file as <paramref name="full"/> (including hardlinks, junctions, 8.3 and UNC aliases); a document with no file of its own has none.</summary>
        private static bool SamePath(string fileName, string full) =>
            !string.IsNullOrEmpty(fileName)
            && CadSettingsFile.IsFullyQualifiedPath(fileName)
            && CadPaths.CompareFiles(fileName, full) == CadFileComparison.Same;

        /// <summary>Shows a document already in memory, as a host that made the drawing itself shows it.</summary>
        /// <param name="document">The document.</param>
        public void OpenDocument(CadDocument document) => OpenDocument(document, null);

        /// <summary>
        /// Shows a document already in memory under a key of its own in the list, so that two documents of one name are both
        /// listed; a document given again under its key replaces the one shown there, as a drawing made again does, and that one is
        /// closed as CLOSE closes it, unless it has changes not saved. Then a document with no file is listed under a key of its
        /// own and both stay open; but a key that is a file's path, a document opened from that file, shows the drawing already open
        /// and says in the command line that it has changes not saved, and the document given is not opened: it is listed
        /// nowhere and no extension is told of it. A document
        /// listed already, under its file since it was saved there, is shown in its row, not listed twice; and a file of a
        /// folder that a document listed under a key of its own is saved to has no row of its own while that document is open.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="key">The key; null for its file name or title.</param>
        public void OpenDocument(CadDocument document, string key)
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            bool named = key == null || string.Equals(key, document.FileName, StringComparison.Ordinal);
            key = key ?? document.FileName ?? document.Title;
            string folder =
                string.IsNullOrEmpty(document.FileName) || !System.IO.Path.IsPathRooted(document.FileName)
                    ? CadTexts.Get("ui.main.open-drawings")
                    : System.IO.Path.GetDirectoryName(document.FileName);
            CadDocument replaced = null;
            string meanwhile = null;

            if (!_files.TryGetValue(key, out KnownFile known) || known.Document != document)
            {
                // A document listed already under another key, as one saved since under its file, is shown there.
                KnownFile listed = _files
                    .Values.Where(f => f.Document == document)
                    .OrderBy(f => f.Path, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(f => f.Path, StringComparer.Ordinal)
                    .FirstOrDefault();

                if (listed != null)
                {
                    known = listed;
                }
                else
                {
                    if (known?.Document != null && known.Document.IsModified)
                    {
                        // Changes not saved are not thrown away by a drawing of the same key. A file already open with changes is
                        // shown, not opened twice; a drawing with no file is named and listed under a key of its own, and both stay.
                        if (System.IO.Path.IsPathRooted(key))
                        {
                            Show(known);
                            Say(
                                CadTexts.Format(
                                    "ui.main.is-open-with-changes-not-saved",
                                    System.IO.Path.GetFileName(key)
                                )
                            );
                            return;
                        }

                        string free = FreeKey(key);

                        if (named && !document.HasFile)
                        {
                            document.Rename(free);
                        }

                        key = free;
                    }
                    else if (known?.Document != null)
                    {
                        // The document shown under the key before is closed, as CLOSE closes it: its command ended, its plugins,
                        // its routines' reactors and files, and the extensions let go.
                        known.Session.EndCommands(CadEndReason.DrawingClosed);
                        LetGoOfDocument(known);
                        replaced = known.Document;
                    }

                    known = new KnownFile(key, folder);
                    meanwhile = HoldOrReadOnly(document);
                    Attach(known, document);
                    _files[key] = known;
                    NoteCreated(document);
                }
            }

            Show(known);
            RaiseCreatedIfPending(document);

            if (replaced != null)
            {
                PluginDocuments.RaiseDestroyed(replaced);
            }

            RaiseOpenDocumentsChanged();
            Say(
                CadTexts.Format(
                    "ui.main.opened-entities-layers",
                    document.Title,
                    Count(document.EntityCount),
                    Count(document.Layers.Count)
                )
            );
            SayOpenedReadOnly(meanwhile);
        }

        /// <summary>
        /// The key a document with no file is listed under when its name may be a document's already: "room.dxf (recovered)" is
        /// followed by "room.dxf (recovered 2)" and then "(recovered 3)", "Test Block Window - PANEL" by "Test Block Window -
        /// PANEL 2", so that two documents of one name are both open and neither takes the other's place.
        /// </summary>
        /// <param name="key">The key the document would be listed under.</param>
        /// <returns>The key, or the first of the numbered ones that nothing is listed under.</returns>
        private string FreeKey(string key)
        {
            if (!_files.ContainsKey(key))
            {
                return key;
            }

            bool bracketed = key.EndsWith(")", StringComparison.Ordinal);
            string stem = bracketed ? key.Substring(0, key.Length - 1) : key;

            for (int number = 2; ; number++)
            {
                string candidate = stem + " " + number.ToString(CultureInfo.InvariantCulture) + (bracketed ? ")" : "");

                if (!_files.ContainsKey(candidate))
                {
                    return candidate;
                }
            }
        }

        /// <summary>
        /// Gives a document with no file the name no open drawing is listed under, as <see cref="FreeKey"/> numbers it, so that the
        /// title bar, the list, the extensions and Remote all read "room.dxf (recovered 2)". A document with a file keeps its name.
        /// </summary>
        private void NameFreely(CadDocument document)
        {
            if (document.HasFile || document.FileName == null)
            {
                return;
            }

            string name = FreeKey(document.FileName ?? document.Title);

            if (!string.Equals(name, document.FileName, StringComparison.Ordinal))
            {
                document.Rename(name);
            }
        }

        /// <summary>Looks again for the DXF files of the folders listed, whichever view of the list is shown.</summary>
        public void Refresh()
        {
            foreach (
                string folder in _files.Values.Select(f => f.Folder).Distinct(StringComparer.OrdinalIgnoreCase).ToList()
            )
            {
                ListFolder(folder);
            }

            RebuildRows();
        }

        /// <summary>
        /// Lists the DXF and DWG files of a folder in the list of files, as opening a file of it would, without opening any. A
        /// file listed from the folder before, not open, and gone from the disk now is taken off the list, so a host that
        /// keeps its drawings in a folder calls this again after it made or deleted one. A folder that is not there lists
        /// nothing. The files of a folder with 30 drawings are 30 rows under one header, none of them open.
        /// </summary>
        /// <param name="folder">The path of the folder.</param>
        /// <exception cref="ArgumentNullException">Thrown when the folder is null or empty.</exception>
        public void ShowFolder(string folder)
        {
            if (string.IsNullOrWhiteSpace(folder))
            {
                throw new ArgumentNullException(nameof(folder));
            }

            // The folder as Open names it, with no separator at its end.
            string full = System.IO.Path.GetDirectoryName(
                System.IO.Path.GetFullPath(System.IO.Path.Combine(folder, "x"))
            );

            foreach (
                KeyValuePair<string, KnownFile> gone in _files
                    .Where(p =>
                        p.Value.Document == null
                        && System.IO.Path.IsPathRooted(p.Value.Path)
                        && string.Equals(
                            System.IO.Path.GetDirectoryName(p.Value.Path),
                            full,
                            StringComparison.OrdinalIgnoreCase
                        )
                        && CadShareProbe.Shared.Answers(p.Value.Path)
                        && !System.IO.File.Exists(p.Value.Path)
                    )
                    .ToList()
            )
            {
                _files.Remove(gone.Key);
            }

            ListFolder(full);
            RebuildRows();
        }

        /// <summary>Opens or shows the file of a row of the list; a header does nothing.</summary>
        /// <param name="row">The row.</param>
        public void Activate(FileRowViewModel row)
        {
            if (row == null || row.IsHeader || row.Path == null)
            {
                return;
            }

            if (PluginDocuments.IsActivationLocked)
            {
                return;
            }

            if (_files.TryGetValue(row.Path, out KnownFile known) && known.Document != null)
            {
                Show(known);
            }
            else
            {
                Open(row.Path);
            }
        }

        /// <summary>Shows a space of the document: model space or a layout. The command running ends and the selection, which belongs to a space, is cleared. A click on a tab is an undo step and a change of the drawing; the program showing a space of its own accord (a sheet shown as a drawing is opened, a space asked for on the command line of the app) passes <paramref name="asStep"/> false and leaves the drawing as it was.</summary>
        /// <param name="space">The space.</param>
        /// <param name="asStep">Whether the switch is an undo step, as a tab clicked; false for a switch the user did not make.</param>
        public void SelectSpace(CadSpace space, bool asStep = true)
        {
            if (
                _current == null
                || space == null
                || space == _current.Document.CurrentSpace
                || !_current.Document.Spaces.Contains(space)
                || _current.Document.BlockEditor != null
            )
            {
                return;
            }

            CadSpace previous = _current.Document.CurrentSpace;
            KeepOpenTextEditor();
            _current.Session.EndCommands(CadEndReason.LayoutTab);
            if (asStep)
            {
                _current.Document.ShowSpace(space);
            }
            else
            {
                _current.Document.CurrentSpace = space;
                _current.Document.Selection.Clear();
            }

            TrackPreviousSpace(previous, space);

            foreach (SpaceTabViewModel tab in SpaceTabs)
            {
                tab.IsActive = tab.Space == space;
            }

            RaiseSpace();
            SyncHistory();
        }

        /// <summary>Picks at a point of the drawing with no command running, as a click does: see <see cref="ClickAt"/>.</summary>
        /// <param name="x">The X of the point.</param>
        /// <param name="y">The Y of the point.</param>
        /// <param name="tolerance">The greatest distance in drawing units; the canvas gives 5 pixels over the zoom.</param>
        /// <param name="toggle">Whether Shift is held.</param>
        /// <returns>The handle picked, or null.</returns>
        public string PickAt(double x, double y, double tolerance, bool toggle)
        {
            return _current == null ? null : CadPicking.Pick(_current.Document, Space, x, y, tolerance, toggle);
        }

        /// <summary>
        /// A left click on the canvas at a point of the drawing, as the canvas makes it. With a command waiting for a point it
        /// takes the point <see cref="Snap"/> gives within the aperture; at "Select objects:" it picks the object there; with no
        /// command running the entity nearest within the aperture is added to the selection, or added or removed with
        /// <paramref name="shift"/>, and a click on nothing clears the selection.
        /// </summary>
        /// <param name="point">The point under the cursor.</param>
        /// <param name="aperture">How near, in drawing units: the canvas gives 5 pixels over the zoom to pick, 10 to snap.</param>
        /// <param name="shift">Whether Shift is held.</param>
        /// <returns>Whether the selection or the command changed.</returns>
        public bool ClickAt(GeoPoint2 point, double aperture, bool shift = false)
        {
            if (_current == null)
            {
                return false;
            }

            _current.Session.Cursor = point;
            bool changed = CadPicking.Click(_current.Document, Space, _current.Session, Snap, point, aperture, shift);
            SyncHistory();
            return changed;
        }

        /// <summary>
        /// A box dragged on the canvas: a window takes the entities wholly inside it, a crossing those it touches. With no
        /// command running what it takes is added to the selection, or removed with <paramref name="remove"/> (Shift); at
        /// "Select objects:" it answers the prompt.
        /// </summary>
        /// <param name="box">The box in drawing units.</param>
        /// <param name="crossing">Whether it is a crossing box (dragged right to left).</param>
        /// <param name="remove">Whether Shift is held.</param>
        /// <returns>The handles the box took.</returns>
        public IReadOnlyList<string> SelectBox(DisplayBox box, bool crossing, bool remove)
        {
            if (_current == null)
            {
                return Array.Empty<string>();
            }

            IReadOnlyList<string> found = CadPicking.BoxDone(
                _current.Document,
                Space,
                _current.Session,
                box,
                crossing,
                remove
            );
            SyncHistory();
            return found;
        }

        /// <summary>Gets the point a click at a point of the drawing would take now, and which snap gives it; null with no point prompt waiting.</summary>
        /// <param name="point">The point under the cursor.</param>
        /// <param name="aperture">How near, in drawing units.</param>
        /// <returns>The snap, or null.</returns>
        public CadSnapResult SnapAt(GeoPoint2 point, double aperture)
        {
            if (_current == null || !CadPicking.WantsPoint(_current.Session))
            {
                return null;
            }

            return CadPicking.Snap(
                _current.Document,
                Space,
                Snap,
                point,
                aperture,
                _current.Session.Prompt.BasePoint,
                _current.Session.Prompt.SnapFrom,
                _current.Session
            );
        }

        /// <summary>Selects nothing.</summary>
        public void ClearSelection() => _current?.Document.Selection.Clear();

        /// <summary>
        /// Esc: ends the command running, saying *Cancel*; with none running, clears the selection. With the options menu of
        /// dynamic input open it closes the menu alone, and the command goes on; while a drawing is opening in the background,
        /// it stops the opening alone (<see cref="CancelOpening"/>).
        /// </summary>
        public void Escape()
        {
            if (IsDynamicInputMenuOpen)
            {
                CloseDynamicInputMenu();
                return;
            }

            // Esc throws away what is typed on the command line, the AutoComplete list with it, as AutoCAD's does.
            CommandText = string.Empty;
            CloseSuggestions();

            if (CancelOpening())
            {
                return;
            }

            if (_current == null)
            {
                return;
            }

            if (_current.Session.IsRunning || _current.Session.IsAwaitingLisp)
            {
                _current.Session.Escape();
                SyncHistory();
            }
            else
            {
                // At the Command prompt Esc says so, as AutoCAD's does.
                _current.Session.Write(CadTexts.Get("cmd.common.cancel"));
                SyncHistory();
                ClearSelection();
            }
        }

        /// <summary>
        /// Enter or Space with nothing typed: the prompt's default or the end of the selection; with no command running, the last
        /// command again. A field of dynamic input locked by Tab gives the point instead (<see cref="TabDynamicInput"/>).
        /// </summary>
        public void Enter()
        {
            if (!TakeDynamicInput(string.Empty))
            {
                Execute(string.Empty);
            }
        }

        /// <summary>
        /// Enter by the pointer, a right-click that is Enter: what is typed in the command line is run as the key Enter in the
        /// command line runs it (a "500" typed at the radius gives 500, not the default), a field of dynamic input locked by Tab
        /// gives the point, and with nothing typed it is <see cref="Enter"/>.
        /// </summary>
        public void EnterByClick()
        {
            if (CommandText.Trim().Length > 0)
            {
                SubmitCommand();
            }
            else
            {
                Enter();
            }
        }

        /// <summary>
        /// Runs what is typed in the command line, then empties it. While the fields of dynamic input are shown, a number typed
        /// into one, or a field locked by Tab, gives the point with the cursor's value in the other; a coordinate typed whole,
        /// "@300&lt;0" or "10,20", goes to the command line as typed.
        /// </summary>
        public void SubmitCommand()
        {
            string text = CommandText;
            CommandText = string.Empty;
            CloseSuggestions();
            _recall = -1;

            if (!TakeDynamicInput(text))
            {
                Execute(text);
            }
        }

        /// <summary>
        /// Runs a line of the command line through the session: a command's name or alias, or the answer to the prompt waiting.
        /// Words parted by spaces go in one by one, as Space ends each in AutoCAD, so that "ZOOM E" zooms to the extents; a
        /// prompt for text takes the line whole. An empty line is Enter.
        /// </summary>
        /// <param name="input">The line.</param>
        public void Execute(string input)
        {
            _executingLine++;

            try
            {
                ExecuteLine(input);
            }
            finally
            {
                _executingLine--;

                // What a script or a routine the line ran left to be written goes to the settings file now, in one write.
                if (_current?.Session?.IsScriptRunning != true)
                {
                    FlushSettings();
                }
            }
        }

        private void ExecuteLine(string input)
        {
            if (RefusedWhileOpening(input))
            {
                return;
            }

            // The tiles of model space read the view shown before a command changes them.
            if (_current != null)
            {
                AttachTiles(_current);

                // What a drag of real-time pan or zoom has not written yet (through a viewport) is written before an option acts on the view.
                if ((_current.Session.Prompt?.Realtime ?? CadRealtimeMode.None) != CadRealtimeMode.None)
                {
                    CommitPendingView?.Invoke();
                }
            }

            string line = input ?? string.Empty;

            if (line.Trim().Length > 0)
            {
                _inputs.Add(line.Trim());

                if (_inputs.Count > RecallLinesMost)
                {
                    _inputs.RemoveAt(0);
                    _recall = _recall > 0 ? _recall - 1 : _recall;
                }
            }

            if (_current == null)
            {
                string trimmed = line.Trim();

                if (trimmed.Length > 0)
                {
                    Say(CadTexts.Format("ui.main.command", trimmed.ToUpperInvariant()));
                    string command = WithoutCommandPrefixes(trimmed);

                    // NEW and QNEW need no drawing open: they make one, NEW from the template chosen in Select Template.
                    if (command == "NEW")
                    {
                        NewDrawingChoosingTemplate();
                    }
                    else if (command == "QNEW")
                    {
                        NewDrawing();
                    }
                    else if (command == "RIBBON")
                    {
                        // RIBBON and RIBBONCLOSE need no drawing either: the ribbon is the window's.
                        IsRibbonShown = true;
                    }
                    else if (command == "RIBBONCLOSE")
                    {
                        IsRibbonShown = false;
                    }
                    else if (RunWindowCommandWithoutDocument(trimmed))
                    {
                        // QUIT, COMMANDLINE, HIDEPALETTES and the like are the window's too, and need no drawing.
                    }
                    else if (RunPgpR32CommandWithoutDocument(trimmed))
                    {
                        // So are OPEN, RECOVER, DRAWINGRECOVERY, NEWSHEETSET, OPENSHEETSET and the quick views.
                    }
                    else if (!_extensions.Any(e => e.TryRunWithoutDocument(trimmed)))
                    {
                        // With drawings open behind it the Start tab is what refuses, as AutoCAD's takes no commands.
                        Say(
                            _files.Values.Any(f => f.Document != null)
                                ? CadTexts.Get("ui.main.the-start-tab-takes-no-commands")
                                : CadTexts.Get("ui.main.no-drawing-is-open-ctrl-o")
                        );
                    }
                }

                return;
            }

            CadCommandSession session = _current.Session;

            if (line.Trim().Length > 0 && !session.IsRunning)
            {
                NoteCommandTyped(session.Registry, line);
            }

            _deferHistory++;

            try
            {
                session.FeedLine(line);
            }
            finally
            {
                _deferHistory--;

                if (_deferHistory == 0)
                {
                    _historyDirty = false;
                    SyncHistory();
                }
            }

            RunAfterCommand();
        }

        /// <summary>
        /// Ends the command running, as the ^C^C that AutoCAD's macros of New, Open and Save As begin with: the window action
        /// that follows (a dialog) then finds the Command prompt. Nothing where no command runs.
        /// </summary>
        internal void CancelRunningCommand()
        {
            if (_current != null && (_current.Session.IsRunning || _current.Session.IsLispWaiting))
            {
                _current.Session.EndCommands(CadEndReason.WindowAction);
                SyncHistory();
            }
        }

        /// <summary>Asks the window for the Save Drawing As dialog (Ctrl+Shift+S), ending the command running first, as SAVEAS's ^C^C does.</summary>
        internal void RequestSaveAs()
        {
            if (_current == null || RefusedInBlockEditor())
            {
                return;
            }

            CancelRunningCommand();
            SaveAsRequested?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>Starts a command by its name, as a button of the ribbon does, ending any command running first.</summary>
        /// <param name="name">The name: LINE, MOVE, DIMLINEAR.</param>
        public void StartCommand(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return;
            }

            string trimmed = name.Trim();

            if (_current == null)
            {
                if (CanRunWithoutDocument(trimmed))
                {
                    Execute(trimmed);
                }

                return;
            }

            if (RefusedWhileOpening(name))
            {
                return;
            }

            AttachTiles(_current);
            int space = trimmed.IndexOf(' ');
            string commandName = space >= 0 ? trimmed.Substring(0, space) : trimmed;
            string known = _current.Session.Registry.Find(commandName)?.Name
                ?? _current.Session.Registry.FindVariable(commandName)?.Name;

            if (known != null)
            {
                NoteCommandUsed(known);
            }

            if (space >= 0)
            {
                // The words after the name feed the command: one of plain code does not wait in the window's loop.
                using IDisposable more = _current.Session.FeedingMore();

                if (_current.Session.Start(commandName))
                {
                    foreach (
                        string token in trimmed
                            .Substring(space + 1)
                            .Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)
                    )
                    {
                        if (_current.Session.IsRunning)
                        {
                            _current.Session.FeedTyped(token);
                        }
                    }
                }
            }
            else
            {
                _current.Session.Start(trimmed);
            }

            SyncHistory();
            RunAfterCommand();
        }

        /// <summary>
        /// The commands AutoCAD 2021's buttons and menus run transparent (<c>'_pan</c>, <c>'_id</c>, <c>'_script</c>,
        /// <c>'_quickcalc</c>, <c>'_ToolPalettes</c>, <c>'_adcenter</c>, <c>'_style</c>, <c>'_dimstyle</c>, <c>'_ptype</c>,
        /// <c>'_base</c>, <c>'_matchprop</c>, <c>'_units</c>): <see cref="StartButtonCommand"/> gives them to the command
        /// waiting instead of ending it.
        /// </summary>
        private static readonly string[] ButtonTransparents =
        {
            "PAN",
            "ID",
            "QUICKCALC",
            "SCRIPT",
            "TOOLPALETTES",
            "ADCENTER",
            "STYLE",
            "DIMSTYLE",
            "PTYPE",
            "BASE",
            "MATCHPROP",
            "UNITS",
        };

        /// <summary>
        /// Starts the command of a ribbon button or menu entry. When idle, every button runs its command through
        /// <see cref="StartCommand"/> (except closing an already-open modeless palette). While a command waits, PAN, ID,
        /// SCRIPT, QUICKCALC, TOOLPALETTES, ADCENTER, STYLE, DIMSTYLE, PTYPE, BASE, MATCHPROP and UNITS run transparently
        /// (<see cref="CadCommandSession.CanRunTransparent"/>), and modeless palette toggles (Quick Calculator, Tool Palettes,
        /// Design Center, View › Palettes › External References outside the Block Editor) do not cancel the running command.
        /// Every other button, and transparent commands at a prompt for text, is <see cref="StartCommand"/>.
        /// </summary>
        /// <param name="name">The name: LINE, PAN, ID.</param>
        internal void StartButtonCommand(string name)
        {
            string trimmed = name?.Trim();
            string paletteToggle = PaletteToggleProperty(trimmed);
            bool wasShown = paletteToggle != null && IsPaletteToggleShown(trimmed);

            try
            {
                // Commands that work with no drawing open (MCPCONFIG, RECOVER, DRAWINGRECOVERY, NEWSHEETSET, OPENSHEETSET,
                // SHEETSET, SHEETSETHIDE) go through the command line as NEW does; the Sheet Set Manager tile toggles.
                if (_current == null && CanRunWithoutDocument(trimmed))
                {
                    if (string.Equals(trimmed, "SHEETSET", StringComparison.OrdinalIgnoreCase))
                    {
                        ToggleSheetSetManager();
                        return;
                    }

                    Execute(trimmed);
                    return;
                }

                if (_current == null || string.IsNullOrEmpty(trimmed) || RefusedWhileOpening(trimmed))
                {
                    return;
                }

                if (TryRunPaletteButton(trimmed))
                {
                    return;
                }

                if (
                    Array.Exists(ButtonTransparents, t => string.Equals(t, trimmed, StringComparison.OrdinalIgnoreCase))
                    && _current.Session.CanRunTransparent
                )
                {
                    NoteCommandUsed(trimmed);
                    RunTransparently(trimmed);
                    return;
                }

                StartCommand(name);
            }
            finally
            {
                // A ribbon ToggleButton flips IsChecked via SetCurrentValue before invoking Command; if the click did
                // not change the palette's shown state (for example, refused while a drawing is opening or with no
                // window handler), re-raising the property syncs the OneWay binding back to the actual state.
                if (paletteToggle != null && IsPaletteToggleShown(trimmed) == wasShown)
                {
                    Raise(paletteToggle);
                }
            }
        }

        /// <summary>Gets the shown-state property name for a ribbon palette toggle button, or null for any other command.</summary>
        private static string PaletteToggleProperty(string name)
        {
            if (string.Equals(name, "QUICKCALC", StringComparison.OrdinalIgnoreCase))
            {
                return nameof(IsQuickCalcShown);
            }

            if (string.Equals(name, "TOOLPALETTES", StringComparison.OrdinalIgnoreCase))
            {
                return nameof(IsToolPalettesShown);
            }

            if (string.Equals(name, "ADCENTER", StringComparison.OrdinalIgnoreCase))
            {
                return nameof(IsDesignCenterShown);
            }

            if (string.Equals(name, "SHEETSET", StringComparison.OrdinalIgnoreCase))
            {
                return nameof(IsSheetSetShown);
            }

            if (string.Equals(name, "LAYER", StringComparison.OrdinalIgnoreCase))
            {
                return nameof(IsLayerManagerShown);
            }

            return null;
        }

        /// <summary>Gets the current shown state for a ribbon palette toggle command.</summary>
        private bool IsPaletteToggleShown(string name)
        {
            if (string.Equals(name, "QUICKCALC", StringComparison.OrdinalIgnoreCase))
            {
                return _isQuickCalcShown;
            }

            if (string.Equals(name, "TOOLPALETTES", StringComparison.OrdinalIgnoreCase))
            {
                return _isToolPalettesShown;
            }

            if (string.Equals(name, "ADCENTER", StringComparison.OrdinalIgnoreCase))
            {
                return _isDesignCenterShown;
            }

            if (string.Equals(name, "SHEETSET", StringComparison.OrdinalIgnoreCase))
            {
                return _isSheetSetShown;
            }

            if (string.Equals(name, "LAYER", StringComparison.OrdinalIgnoreCase))
            {
                return _isLayerManagerShown;
            }

            return false;
        }

        /// <summary>
        /// Handles ribbon buttons for modeless palettes (Quick Calculator, Tool Palettes, Design Center and View › Palettes ›
        /// External References). When idle and closed, returns false so <see cref="StartButtonCommand"/> runs the command through
        /// <see cref="StartCommand"/> (history, Enter repeat, Recent Commands, LISP reactors and Block Editor refusals). While a
        /// command runs, opens or closes transparently (or directly at a text prompt) without cancelling the command, refusing
        /// External References inside the Block Editor.
        /// </summary>
        private bool TryRunPaletteButton(string name)
        {
            if (string.Equals(name, "QUICKCALC", StringComparison.OrdinalIgnoreCase))
            {
                if (IsQuickCalcShown && CloseQuickCalc != null)
                {
                    if (ShowHiddenPalette("QuickCalc"))
                    {
                        return true;
                    }

                    CloseQuickCalc();
                    return true;
                }

                if (_current.Session.IsRunning && !_current.Session.CanRunTransparent)
                {
                    if (!OpenQuickCalc())
                    {
                        Say(CadTexts.Get("ui.main.quickcalc-is-shown-by-the-window"));
                    }

                    return true;
                }

                return false;
            }

            if (string.Equals(name, "TOOLPALETTES", StringComparison.OrdinalIgnoreCase))
            {
                return ToggleToolPalettes();
            }

            if (string.Equals(name, "ADCENTER", StringComparison.OrdinalIgnoreCase))
            {
                return ToggleDesignCenter();
            }

            if (string.Equals(name, "SHEETSET", StringComparison.OrdinalIgnoreCase))
            {
                return ToggleSheetSetManager();
            }

            if (string.Equals(name, "EXTERNALREFERENCES", StringComparison.OrdinalIgnoreCase))
            {
                if (IsBlockEditing)
                {
                    if (_current.Session.IsRunning)
                    {
                        Say(CadBlockEditor.NotAllowedSaid);
                        return true;
                    }

                    return false;
                }

                if (IsExternalReferencesShown && CloseExternalReferences != null)
                {
                    if (ShowHiddenPalette("ExternalReferences"))
                    {
                        return true;
                    }

                    CloseExternalReferences();
                    return true;
                }

                if (_current.Session.IsRunning && ShowExternalReferences != null)
                {
                    ShowExternalReferences(new ExternalReferencesViewModel(this));
                    return true;
                }

                return false;
            }

            if (string.Equals(name, "PARAMETERS", StringComparison.OrdinalIgnoreCase))
            {
                return ToggleParameters();
            }

            if (string.Equals(name, "LAYER", StringComparison.OrdinalIgnoreCase))
            {
                return ToggleLayerManagerFromRibbon();
            }

            return false;
        }

        /// <summary>
        /// Zooms to the extents as the Zoom Extents button of AutoCAD 2021 does, <c>'_zoom _e</c>: with a command waiting the
        /// view zooms and the command goes on at the prompt it was at. At ZOOM's own prompt, which takes no <c>'ZOOM</c>, E is
        /// its answer. At a prompt that takes no <c>'ZOOM</c> (TEXT's "Enter text:") the view is zoomed with no command and no
        /// undo step, the prompt left unanswered. With no command running it is ZOOM E.
        /// </summary>
        private void ZoomExtentsFromButton()
        {
            CadCommandSession session = _current?.Session;

            if (session == null || !session.IsRunning)
            {
                Execute("ZOOM E");
            }
            else if (RefusedWhileOpening("ZOOM E"))
            {
                return;
            }
            else if (session.Current?.Name == "ZOOM")
            {
                AttachTiles(_current);
                session.FeedTyped("E");
                SyncHistory();
                RunAfterCommand();
            }
            else if (session.CanRunTransparent)
            {
                RunTransparently("ZOOM", "E");
            }
            else
            {
                ZoomExtents();
            }
        }

        /// <summary>Types a command with an apostrophe at the prompt waiting, then the words it asks for one after another while it runs.</summary>
        private void RunTransparently(string name, params string[] answers)
        {
            AttachTiles(_current);
            CadCommandSession session = _current.Session;
            session.FeedTyped("'" + name);

            foreach (string answer in answers)
            {
                // Should the command be refused inside the one waiting, it is not running: the word is not its answer.
                if (session.IsTransparent)
                {
                    session.FeedTyped(answer);
                }
            }

            SyncHistory();
            RunAfterCommand();
        }

        /// <summary>Erases the selected objects, as the Delete key does; nothing with none selected or a command running.</summary>
        public void EraseSelection()
        {
            if (_current != null && !_current.Session.IsRunning && _current.Document.Selection.Count > 0)
            {
                StartCommand("ERASE");
            }
        }

        /// <summary>
        /// Gets or sets what records the view the wheel or the middle button gave the canvas and has not recorded yet (it does so
        /// once the view has been still for 80 milliseconds): <see cref="Undo"/> and <see cref="Redo"/> call it first, so that the
        /// Undo button, the menu and the shortcut take the gesture just made, not the step before it. The workspace sets it to its
        /// canvas; null for none.
        /// </summary>
        public Action CommitPendingView { get; set; }

        /// <summary>Undoes the last step (Ctrl+Z), ending any command running first.</summary>
        /// <returns>Whether a step was undone.</returns>
        public bool Undo()
        {
            if (_current == null)
            {
                return false;
            }

            CommitPendingView?.Invoke();

            // The same path as U typed on the command line: the session's command, which ends any command running first.
            int undone = _current.Document.UndoneCount;
            StartCommand("U");
            return _current.Document.UndoneCount != undone;
        }

        /// <summary>Redoes the step undone last (Ctrl+Y).</summary>
        /// <returns>Whether a step was redone.</returns>
        public bool Redo()
        {
            if (_current == null)
            {
                return false;
            }

            // Nothing to redo: a command running is left alone, as AutoCAD's greyed Redo leaves it.
            if (!_current.Document.HasStepsToRedo && _current.Session.IsRunning)
            {
                return false;
            }

            CommitPendingView?.Invoke();

            // AutoCAD 2021's ID_Redo macro (^C^C_mredo 1): cancels any command running, then runs MREDO 1 so
            // repeated Ctrl+Y / Redo clicks step through the redo list instead of stopping after one batch.
            int redone = _current.Document.RedoneCount;
            StartCommand("MREDO 1");
            return _current.Document.RedoneCount != redone;
        }

        /// <summary>Saves the drawing to its file (Ctrl+S); one with no file yet ends any command running (outside a tool run) and raises <see cref="SaveAsRequested"/>.</summary>
        /// <returns>Whether it was saved.</returns>
        public bool Save()
        {
            if (_current == null || RefusedInBlockEditor())
            {
                return false;
            }

            // A hold lost and the file written since makes the drawing read-only now, and the box says why.
            CadDocument saved = _current.Document;
            bool writable = !saved.IsReadOnly;
            saved.CheckHold();
            string lost =
                writable && saved.IsReadOnly
                    ? saved.ReadOnlyReason + Environment.NewLine + Environment.NewLine
                    : string.Empty;

            if (_current.Document.IsReadOnly)
            {
                Say(CadDrawingLock.WriteProtected);

                if (!_savingMany)
                {
                    Warn(lost + CadDrawingLock.WriteProtectedNotice);
                }

                return false;
            }

            if (_current.Document.NeedsSaveAs)
            {
                if (SaveAsRequested == null)
                {
                    Say(
                        _current.Document.HasFile
                            ? CadTexts.Get("ui.main.the-drawing-was-opened-from-a")
                            : CadTexts.Get("ui.main.the-drawing-has-no-file-yet")
                    );
                    return false;
                }

                if (!_current.Session.SavingForRun && !_savingAll)
                {
                    CancelRunningCommand();
                }

                _saveAsTried = false;
                SaveAsRequested(this, EventArgs.Empty);
                _saveAsCancelled = !_saveAsTried;
                return !HasUnsavedChanges;
            }

            return SaveAs(_current.Document.FileName);
        }

        /// <summary>Refuses a drawing save while the Block Editor is open, in typed QSAVE's words.</summary>
        private bool RefusedInBlockEditor()
        {
            if (!IsBlockEditing)
            {
                return false;
            }

            Say(CadBlockEditor.NotAllowedSaid);
            return true;
        }

        /// <summary>
        /// Saves the drawing to a file, which it is then known by in the list. The file of another document open, a model
        /// drawing saved as B-101.dxf among them, is refused until that document is closed.
        /// </summary>
        /// <param name="path">The path of the file.</param>
        /// <returns>Whether it was saved; why not is said on the command line.</returns>
        public bool SaveAs(string path) => SaveAs(path, null);

        /// <summary>
        /// Saves the drawing to a file of the type the Save Drawing As dialog chose, as <see cref="SaveAs(string)"/> does: a DXF
        /// of that type's version, "AutoCAD 2010/LT2010 DXF (*.dxf)" as AC1024, what that version could not hold said on the
        /// command line; the DWG type, or no type, the drawing as it was last saved, a DWG as AutoCAD 2018.
        /// </summary>
        /// <param name="path">The path of the file.</param>
        /// <param name="fileType">The type of <see cref="CreateSaveAsJob"/> chosen; null for none.</param>
        /// <returns>Whether it was saved; why not is said on the command line.</returns>
        public bool SaveAs(string path, string fileType)
        {
            // What SAVE's dialog gives is a copy; anything saved after it renames as before.
            bool asCopy = _saveCopyAsked;
            _saveCopyAsked = false;

            if (_current == null || string.IsNullOrWhiteSpace(path) || RefusedInBlockEditor())
            {
                return false;
            }

            if (_current.Document.RefEdit != null)
            {
                Say(_current.Document.RefEdit.NotAllowedFor("QSAVE"));
                return false;
            }

            // The type AutoCAD Drawing Template, or a name ending in .dwt: a template, after its Template Options.
            CadTemplateOptionsRequest template = null;

            try
            {
                bool isTemplateName = CadDrawingFile.IsTemplateName(path);

                if (
                    fileType == CadExportJob.Template
                    || (isTemplateName && (fileType == null || CadExportJob.DwgVersionOfType(fileType) != null))
                )
                {
                    path = isTemplateName ? path : System.IO.Path.ChangeExtension(path, ".dwt");
                    template = AskTemplateOptions(path);

                    if (template == null)
                    {
                        return false;
                    }
                }
            }
            catch (Exception ex)
                when (ex is ArgumentException || ex is NotSupportedException || ex is System.IO.PathTooLongException)
            {
                Say(CadTexts.Format("ui.main.cannot-save", path, ex.Message));
                return false;
            }

            return SaveAs(path, fileType, template, asCopy: asCopy);
        }

        // Set while the Save Drawing As dialog SAVE asked for is up.
        private bool _saveCopyAsked;

        // SAVE with FILEDIA 1: the Save Drawing As dialog; a drawing that has a file keeps it, the file chosen being a copy.
        private void AskForSaveCopy()
        {
            _saveCopyAsked = true;

            try
            {
                SaveAsRequested?.Invoke(this, EventArgs.Empty);
            }
            finally
            {
                _saveCopyAsked = false;
            }
        }

        /// <summary>Saves the drawing to a file, as a template where <paramref name="template"/> gives its options.</summary>
        private bool SaveAs(
            string path,
            string fileType,
            CadTemplateOptionsRequest template,
            CadDxfSaveOptions dxfOptions = null,
            KnownFile routineFile = null,
            bool asCopy = false
        )
        {
            // The drawing asked to be saved, kept from here to the end: the meter's repaint lets the window's thread run what is
            // queued on it, which may show another drawing or close this one before the file is written.
            KnownFile file = routineFile ?? _current;
            CadDocument document = file.Document;
            CadCommandSession asking = routineFile?.Session;
            _saveAsTried = true;

            // Edits inside the Block Editor go into the block at once while BSAVE has not made them final: saving the drawing
            // here is refused as typed QSAVE and SAVEAS are.
            // A routine's save is checked by the core against its own drawing, which need not be the one shown.
            if (routineFile == null && RefusedInBlockEditor())
            {
                return false;
            }

            // The working set stands in the drawing among its own objects while a reference is edited in place: a file written
            // now would hold the copies, so the Save button, Ctrl+S and the Save As dialog are refused as QSAVE and SAVEAS are.
            if (document.RefEdit != null)
            {
                Say(document.RefEdit.NotAllowedFor("QSAVE"));
                return false;
            }

            // A save the tool of a run asks for goes on under the run's command, which Esc would end. Otherwise what runs ends,
            // down to a form of AutoLISP waiting inside a command (one Esc ends only the form, and the command still refuses the
            // save), after the words typed in the MTEXT editor are kept in the drawing, so that the file holds them.
            // Nor is the routine that asks ended.
            if (routineFile == null && !file.Session.SavingForRun)
            {
                KeepOpenTextEditor();

                if (_savingAll)
                {
                    file.Session.CloseGroup();
                }
                else
                {
                    file.Session.EndCommands(CadEndReason.WindowAction);
                }
            }

            string old = file.Path;
            string copy = null;
            (string LeftOutOfDwg, IReadOnlyList<string> LeftOutOfDxf) left = (string.Empty, Array.Empty<string>());

            try
            {
                // A file another open document has, under its file or under a key of its own, is not written over: that document
                // would leave the list unasked, and the two be saved to one file.
                string target = CadLoadSecurity.StripExtendedPrefix(CadSettingsFile.FullPath(path));
                bool taken = _files.Values.Any(f =>
                    f != file
                    && f.Document != null
                    && f.Document != document
                    && (
                        CadPaths.CompareFiles(f.Path, target) == CadFileComparison.Same
                        || (
                            f.Document.HasFile
                            && CadPaths.CompareFiles(f.Document.FileName, target) == CadFileComparison.Same
                        )
                    )
                );

                if (taken)
                {
                    Say(
                        CadTexts.Format("ui.main.is-open-as-another-drawing-close", CadSettingsFile.FileNameOf(target))
                    );
                    return false;
                }

                if (System.Threading.Interlocked.Increment(ref _saving) == 1)
                {
                    Raise(nameof(IsSaving));
                }

                try
                {
                    using (
                        CadProgressMeter meter = Progress.Start(
                            CadTexts.Format("ui.main.saving", System.IO.Path.GetFileName(target))
                        )
                    )
                    {
                        if (template != null)
                        {
                            document.SaveAsTemplate(
                                path,
                                template.Description,
                                template.IsMetric,
                                meter,
                                _settings.SaveBackup
                            );
                        }
                        else if (
                            asCopy
                            && document.HasFile
                            && CadPaths.CompareFiles(document.FileName, target) != CadFileComparison.Same
                        )
                        {
                            string version = CadDrawingFile.IsDwgName(target) ? document.DwgVersionToSave() : null;

                            if (fileType != null)
                            {
                                string dwg = CadExportJob.DwgVersionOfType(fileType);
                                version = dwg == "AC1032" ? null : dwg ?? CadExportJob.DxfVersionOfType(fileType);
                            }

                            left = document.SaveCopyAsSave(target, version, _settings.SaveBackup);
                            copy = target;
                        }
                        else if (fileType == null)
                        {
                            document.SaveAs(path, meter, _settings.SaveBackup);
                        }
                        else
                        {
                            // The DWG of AutoCAD 2018 is the one a DWG is written as where no version is given, so it gives none; a
                            // DXF type is for a DXF, and for a name ending in .dwg only the DXF of 2018 (the same DWG) is taken.
                            string dwg = CadExportJob.DwgVersionOfType(fileType);
                            string dxf = CadExportJob.DxfVersionOfType(fileType);

                            if (dwg == null && dxf != "AC1032" && CadDrawingFile.IsDwgName(path))
                            {
                                throw new NotSupportedException(
                                    CadTexts.Format("ui.main.a-dwg-is-written-as-autocad", dxf)
                                );
                            }

                            document.SaveAs(
                                path,
                                dwg == "AC1032" ? null : dwg ?? dxf,
                                meter,
                                _settings.SaveBackup,
                                null,
                                dxfOptions
                            );
                        }
                    }
                }
                finally
                {
                    if (System.Threading.Interlocked.Decrement(ref _saving) == 0)
                    {
                        Raise(nameof(IsSaving));
                    }
                }
            }
            catch (Exception ex)
                when (ex is IOException
                    || ex is UnauthorizedAccessException
                    || ex is ArgumentException
                    || ex is NotSupportedException
                    || ex is InvalidOperationException
                )
            {
                // An InvalidOperationException is the drawing refusing, a dry run a program began and has not ended, for one.
                // A write-protected file is not a fault: AutoCAD says its sentence, in a box to a person.
                if (ex.Message == CadDrawingLock.WriteProtected)
                {
                    Say(ex.Message);

                    if (!_savingMany && routineFile == null)
                    {
                        Warn(CadDrawingLock.WriteProtectedNotice);
                    }

                    return false;
                }

                Say(CadTexts.Format("ui.main.cannot-save", path, ex.Message));
                return false;
            }

            string full = document.FileName;

            // A type chosen for the drawing's own file is kept in this run: QSAVE asks no more about it.
            document.FormatChosen |= fileType != null && copy == null;

            // A drawing closed while it was written (by work queued on the window's thread) is not listed again.
            if (file.Document == document && !string.Equals(old, full, StringComparison.OrdinalIgnoreCase))
            {
                if (_files.TryGetValue(old, out KnownFile held) && held == file)
                {
                    _files.Remove(old);
                }

                // The drawing now lives in another file: what autosave kept of the file it had is of no use to it.
                if (System.IO.Path.IsPathRooted(old))
                {
                    DeleteAutosaveCopies(old);
                }

                string oldFolder = file.Folder;
                file.Path = full;
                file.Folder = System.IO.Path.GetDirectoryName(full);

                bool replacedCurrent = false;
                CadDocument replacedDocument = null;

                if (_files.TryGetValue(full, out KnownFile other) && other != file && other.Document != null)
                {
                    replacedCurrent = other == _current;

                    if (replacedCurrent)
                    {
                        other.Document.Selection.Changed -= OnSelectionChanged;
                    }

                    other.Session.EndCommands(CadEndReason.DrawingClosed);
                    replacedDocument = other.Document;
                    LetGoOfDocument(other);
                    other.Document = null;
                    other.Session = null;
                    other.OpenOrder = 0;
                    other.Synced = 0;
                    other.Earlier = Array.Empty<string>();
                    other.Views.Clear();
                }

                _files[full] = file;

                if (replacedCurrent)
                {
                    Show(file);
                }

                if (replacedDocument != null)
                {
                    PluginDocuments.RaiseDestroyed(replacedDocument);
                }

                ListFolder(file.Folder);

                // The file the drawing came from is still on the disk, in the list of all the files, whichever folder it was in.
                ListFolder(oldFolder);
                RebuildRows();
                RaiseOpenDocumentsChanged();
            }

            // A routine's save is told in its own drawing's history.
            Action<string> told =
                asking == null || asking == _current?.Session ? Say : new Action<string>(asking.Write);

            if (copy != null)
            {
                told(CadTexts.Format("ui.main.saved-2", copy));

                if (left.LeftOutOfDwg.Length > 0)
                {
                    told(CadTexts.Format("ui.main.left-out-of-the-dwg", left.LeftOutOfDwg));
                }

                foreach (string sentence in left.LeftOutOfDxf)
                {
                    told(sentence);
                }

                ListFolder(System.IO.Path.GetDirectoryName(copy));
                RebuildRows();
                return true;
            }

            told(CadTexts.Format("ui.main.saved-2", full));
            CadCommands.SayLeftOut(document, told);

            RaiseModified();
            return true;
        }

        /// <summary>
        /// Makes what the Save As dialog of the drawing shown offers, as AutoCAD 2021's Save Drawing As: the DWG types
        /// <see cref="CadExportJob.DwgSaveTypes"/> (2018, 2013, 2010, 2007, 2004, 2000), then a DXF of each version
        /// <see cref="DxfDatabase.Save(string, string)"/> writes, as "AutoCAD 2013/LT2013 DXF (*.dxf)" for AC1027, the newest
        /// first; the type of the drawing's file chosen first: the DWG of the version it was last saved as where the DWG writer
        /// writes it, else AutoCAD 2018, for a drawing opened from a DWG and for a new one (Drawing1.dwg), the DXF of the version
        /// it was last saved as, or of its own version, for any other, and its name with that type's extension in its folder. A drawing of a version that is none of
        /// them, R14, is offered "DXF (*.dxf)" as well, its own. The window shows its dialog and hands the file and the type
        /// chosen to <see cref="SaveAs(string, string)"/>, which writes the version of the type, or a DWG where the name ends in
        /// .dwg. Null with no drawing.
        /// </summary>
        /// <returns>The file asked for; null with no drawing.</returns>
        public CadExportJob CreateSaveAsJob() => BuildSaveAsJob(false);

        /// <summary>
        /// Makes what the Save Drawing As dialog the window shows offers: <see cref="CreateSaveAsJob()"/>'s types with AutoCAD
        /// Drawing Template (*.dwt) listed after the DWG types, as AutoCAD 2021 lists it. The type chosen first is the template
        /// where the drawing is one (saved to a .dwt) and where the dialog is that of Save As › Drawing Template
        /// (<see cref="SaveAsTemplate"/>), which also offers the template folder of Global settings, made where it is missing,
        /// with the drawing's name and the extension .dwt. Null with no drawing.
        /// </summary>
        /// <returns>The file asked for; null with no drawing.</returns>
        public CadExportJob CreateSaveAsDialogJob() => BuildSaveAsJob(true);

        private CadExportJob BuildSaveAsJob(bool listTemplate)
        {
            if (_current == null)
            {
                return null;
            }

            CadDocument document = _current.Document;
            string own = document.SaveVersion ?? document.Database.Version;
            string dxf = CadExportJob.DxfTypeOfVersion(own);
            bool isTemplate = CadDrawingFile.IsTemplateName(document.FileName ?? document.Title);
            // A drawing with no file yet, or brought from R12, is offered the type of Options' File Save "Save as"; so is a DXF.
            string offered =
                isTemplate ? null
                : document.NeedsSaveAs ? _settings.DefaultSaveFormat
                : document.SaveTypeOffered(document.FileName);
            bool dwg =
                isTemplate
                || (
                    offered != null
                        ? CadExportJob.DwgVersionOfType(offered) != null
                        : (document.FileName ?? document.Title).EndsWith(".dwg", StringComparison.OrdinalIgnoreCase)
                );
            string name = document.Title;

            if (CadDrawingFile.IsDrawingName(name) || isTemplate)
            {
                name = name.Substring(0, name.Length - 4);
            }

            name += dwg ? ".dwg" : ".dxf";
            string folder =
                document.HasFile && System.IO.Path.IsPathRooted(document.FileName)
                    ? System.IO.Path.GetDirectoryName(document.FileName)
                    : null;
            var types = new List<string>(CadExportJob.DwgSaveTypes);

            if (listTemplate)
            {
                types.Add(CadExportJob.Template);
            }

            types.AddRange(CadExportJob.DxfSaveTypes);

            if (!types.Contains(dxf))
            {
                types.Add(dxf);
            }

            string file = folder == null ? name : System.IO.Path.Combine(folder, name);
            string type =
                offered != null ? offered
                : dwg ? CadExportJob.DwgTypeOfVersion(document.DwgVersionToSave() ?? "AC1032")
                : dxf;

            if (listTemplate && (isTemplate || _saveAsTemplate))
            {
                type = CadExportJob.Template;
                name = System.IO.Path.ChangeExtension(name, ".dwt");
                file = name;

                if (_saveAsTemplate)
                {
                    string templates = _settings.EffectiveTemplateFolder;
                    file =
                        CadShareProbe.Shared.Answers(templates) && CreateTemplateFolder(templates)
                            ? System.IO.Path.Combine(templates, name)
                            : name;
                }
                else if (folder != null)
                {
                    file = System.IO.Path.Combine(folder, name);
                }
            }

            return new CadExportJob(CadTexts.Get("ui.main.title.save-drawing-as"), types, type, file);
        }

        /// <summary>Makes the template folder where it is missing; false where it cannot be made.</summary>
        private static bool CreateTemplateFolder(string folder)
        {
            try
            {
                System.IO.Directory.CreateDirectory(folder);
                return true;
            }
            catch (Exception ex)
                when (ex is IOException
                    || ex is UnauthorizedAccessException
                    || ex is ArgumentException
                    || ex is NotSupportedException
                )
            {
                return false;
            }
        }

        /// <summary>Makes the view model of the Layer manager over the drawing shown; null with none. Dispose it when the dialog closes.</summary>
        /// <returns>The view model.</returns>
        public LayerManagerViewModel CreateLayerManager() =>
            _current == null
                ? null
                : new LayerManagerViewModel(_current.Document, Say, _current.Session)
                {
                    AskTurnCurrentOff = TurnsCurrentLayerOff,
                    OpenLayerStates = () =>
                    {
                        if (_current != null && !_current.Session.IsRunning)
                        {
                            StartCommand("LAYERSTATE");
                        }
                    },
                };

        /// <summary>Puts the line typed before the one shown into the command line, as Up does.</summary>
        public void RecallPrevious()
        {
            if (_inputs.Count == 0)
            {
                return;
            }

            _recall = _recall < 0 ? _inputs.Count - 1 : Math.Max(0, _recall - 1);
            CommandText = _inputs[_recall];
        }

        /// <summary>Puts the line typed after the one shown into the command line, as Down does; past the last, empties it.</summary>
        public void RecallNext()
        {
            if (_recall < 0)
            {
                return;
            }

            _recall++;

            if (_recall >= _inputs.Count)
            {
                _recall = -1;
                CommandText = string.Empty;
            }
            else
            {
                CommandText = _inputs[_recall];
            }
        }

        /// <summary>Zooms the view of the space shown to its extents, the sheet of a layout among them, as double-clicking the middle button does.</summary>
        public void ZoomExtents()
        {
            if (_current == null)
            {
                return;
            }

            ViewState state = _current.ViewOf(Space, _canvasWidth, _canvasHeight);
            state.SavedTile = null;
            state.InitialLayoutFit = false;
            state.View.ZoomTo(CadZoom.Extents(_current.Document, Space), CadZoom.ExtentsMarginFraction);
            state.FitPending = true;
            Revision++;
            RefreshViewGroup();
        }

        /// <summary>
        /// Tells the view model the canvas's size in device pixels: every view takes it, and a view still fitted to its
        /// extents is fitted again.
        /// </summary>
        /// <param name="width">The width in pixels.</param>
        /// <param name="height">The height in pixels.</param>
        public void SetCanvasSize(double width, double height)
        {
            if (width < 1.0 || height < 1.0)
            {
                return;
            }

            _canvasWidth = width;
            _canvasHeight = height;
            bool redraw = false;

            foreach (KnownFile file in _files.Values)
            {
                foreach (KeyValuePair<CadSpace, ViewState> pair in file.Views)
                {
                    pair.Value.View.Resize(width, height);

                    if (pair.Value.FitPending)
                    {
                        file.Fit(pair.Key, pair.Value);
                        redraw |= file == _current;
                    }
                }
            }

            if (redraw)
            {
                Revision++;
                RefreshViewGroup();
            }
        }

        // The canvas has come to a monitor of another scale and has zoomed the view shown: the views kept of the other tabs
        // and layouts take as many more or fewer pixels to the unit, to show the same part of the drawing when they are come to.
        internal void RescaleKeptViews(double factor)
        {
            CadView shown = View;

            foreach (KnownFile file in _files.Values)
            {
                foreach (ViewState state in file.Views.Values)
                {
                    if (!ReferenceEquals(state.View, shown))
                    {
                        state.View.ZoomAt(state.View.Width / 2.0, state.View.Height / 2.0, factor);
                    }
                }
            }
        }

        /// <summary>Tells the view model the user zoomed or panned the view shown, so a new canvas size no longer refits it.</summary>
        public void NotifyViewChangedByUser()
        {
            if (_current != null)
            {
                _current.ViewOf(Space, _canvasWidth, _canvasHeight).FitPending = false;
            }

            ForgetPickedViewIfMoved();
            RefreshViewGroup();
        }

        /// <summary>
        /// The view of the drawing shown was moved by a call of its editor (a plugin's, a program's through Remote): the canvas
        /// draws the new view at once, and a new canvas size no longer refits it. Inside a command the step is not committed
        /// until it ends, so the document's change event is not what tells the canvas.
        /// </summary>
        private void OnSessionViewChanged(object sender, EventArgs e)
        {
            if (_current == null || sender != _current.Session)
            {
                return;
            }

            NotifyViewChangedByUser();
            Revision++;
        }

        /// <summary>Copies into <see cref="History"/> what the session has written since, as after a grip drag the canvas made.</summary>
        public void RefreshHistory() => SyncHistory();

        /// <summary>Sets the coordinates the status bar shows, in the current UCS, as AutoCAD's: the world point (100, 50) in a UCS of origin (100, 0) shows "X 0.00   Y 50.00".</summary>
        /// <param name="x">The X of the drawing point under the cursor, in world coordinates.</param>
        /// <param name="y">The Y.</param>
        public void SetCursor(double x, double y) => SetCursor(x, y, new GeoPoint2(x, y));

        /// <summary>
        /// Sets the coordinates the status bar shows, as <see cref="SetCursor(double, double)"/> does, and the point the rubber band
        /// ends at, which the fields of dynamic input measure to: with an endpoint snapped at (1 300, 1 400) and the cursor a
        /// few pixels off it, LINE's next point from (1 000, 1 000) shows a length of 500 and an angle of 53.1.
        /// </summary>
        /// <param name="x">The X of the drawing point under the cursor, in world coordinates.</param>
        /// <param name="y">The Y.</param>
        /// <param name="bandEnd">Where the rubber band ends, snapped, ortho or polar, in world coordinates; the cursor where nothing holds it.</param>
        public void SetCursor(double x, double y, GeoPoint2 bandEnd)
        {
            _bandAt = bandEnd;
            var cursor = new GeoPoint2(x, y);
            _cursorAt = cursor;
            DropRefused(cursor);
            GeoPoint2 shown = Ucs.ToUcs(cursor);
            DxfDatabase database = _current?.Document.Database;

            // A drawing in units other than decimal (LUNITS 2) shows them as AutoCAD does, 1'-3 1/2"; decimal keeps the settings' style.
            CursorText =
                database != null && database.Lunits != 2
                    ? "X "
                        + CadUnits.Length(shown.X, database.Lunits, database.Luprec)
                        + "   Y "
                        + CadUnits.Length(shown.Y, database.Lunits, database.Luprec)
                    : "X "
                        + _settings.FormatNumber(shown.X, _settings.CoordinateDecimals)
                        + "   Y "
                        + _settings.FormatNumber(shown.Y, _settings.CoordinateDecimals);
        }

        /// <summary>Formats a whole number as the design writes it, thousands set apart by a space: 2 418.</summary>
        /// <param name="value">The number.</param>
        /// <returns>The text.</returns>
        public static string Count(int value) => value.ToString("#,0", Spaced);

        private static string Coordinates(double x, double y) =>
            "X " + x.ToString("#,0.00", Spaced) + "   Y " + y.ToString("#,0.00", Spaced);

        /// <summary>The commands of the session: AutoCAD's of C2, the window's commands and variables, and the extensions'.</summary>
        private CadCommandRegistry Commands(KnownFile file)
        {
            CadCommandRegistry registry = CadCommandRegistry.CreateDefault();
            registry.Add(new CadCommand("CLOSE", CloseCommandBody));
            registry.Add(new CadCommand("REVERT", RevertCommandBody));
            registry.Add(new CadCommand("SELECT", SelectCommandBody));
            AddCloseAllWindowCommands(registry);
            AddWindowCommands(registry);
            AddWindowVariables(registry, file);
            AddWorkspaceVariables(registry);
            AddFontVariables(registry);
            AddPythonCommands(registry);
            AttachPlugins(registry);

            foreach (CadWorkspaceExtension extension in _extensions)
            {
                extension.AddCommands(registry);
            }

            ApplyShortcuts(registry);

            return registry;
        }

        /// <summary>
        /// Tells whether an Esc key message is the one that stopped a routine of AutoLISP, which the window's thread could not take
        /// while it waited for the routine and takes now: it must not also cancel the next question or clear the selection.
        /// </summary>
        /// <param name="timestamp">The time stamp of the key message.</param>
        /// <returns>True when the message is to be dropped.</returns>
        internal bool IsStoppedEscape(int timestamp) => _escapePoll.IsQueuedPress(timestamp);

        /// <summary>REINIT in one drawing read acad.pgp into it: the other drawings read it too, as AutoCAD's REINIT does for the session.</summary>
        private void OnPgpReloaded(object sender, EventArgs e)
        {
            foreach (
                KnownFile file in _files.Values.Where(f => f.Session != null && !ReferenceEquals(f.Session, sender))
            )
            {
                CadCommands.ReloadPgp(file.Session);
            }
        }

        private void Attach(KnownFile file, CadDocument document)
        {
            file.Document = document;

            if (LocksFiles)
            {
                document.LockFile();
            }

            document.Overwritten += OnOverwritten;

            if (file.OpenOrder == 0)
            {
                file.OpenOrder = ++_openCount;
            }

            file.Drafting = ReadDrafting(document);
            file.Session = new CadCommandSession(document, Commands(file));
            file.Session.InputHistoryModeSource = () => _settings.InputHistoryMode;
            file.Session.UserPgpPathSource = () => PgpPath;
            file.Session.PgpReloaded += OnPgpReloaded;
            file.Session.ViewOfSpace = space => file.Views.TryGetValue(space, out ViewState state) ? state.View : null;
            document.FieldVariable = CadCommands.VariableLookup(file.Session);
            file.Session.PromptChanged += OnPromptChanged;
            file.Session.CodeWrote += OnCodeWrote;
            file.Session.VariableSetByProgram += (s, e) => KeepAppVariables(file.Session);
            file.Session.ScriptStepped = () => ShownAfterScriptStep(file.Session);
            file.Session.TypedWordTaker = word =>
                ReferenceEquals(_current?.Session, file.Session) && TakeSnapOverride(file.Session, word);
            file.Session.UiRequested += OnUiRequested;
            file.Session.InputRefused += (s, e) =>
            {
                if (_settings.BeepOnError)
                {
                    Beep?.Invoke();
                }
            };
            file.Session.ViewChanged += OnSessionViewChanged;
            file.Session.Documents = PluginDocuments;
            file.Session.DclHost = _dclHost;
            file.Session.LoadSecurity = _loadSecurity;
            file.Session.LispEnvironment = _lispEnvironment;
            file.Session.Lisp.HelpOpener = PlotHelp.Open;
            file.Session.Lisp.AppStarter = LispApps.Start;
            file.Session.Lisp.InterruptPoll = _escapePoll.Pressed;
            file.Session.Lisp.InterruptPollEnded = _escapePoll.Ended;
            SeedRevcloudLengths(file.Session);
            SeedArrayAssociativity(file.Session);
            SeedLayerIsolate(file.Session);
            SeedPlotTransparencyOverride(file.Session);
            SeedAppVariables(file.Session);
            file.Session.SelectionFilter.FilePath = FilterListsPath;
            file.Session.Clipboard = _clipboard;
            file.Session.SpellDictionaryPath = _spellDictionaryPath;
            file.Session.PlotStamp = _plotStamp;
            file.Session.SheetSetOptions = SheetSetOptions;
            file.Session.TransmittalSetups = _settings.TransmittalSetups;
            file.Session.Progress = Progress;
            ApplyTextDefaults(file.Session);
            document.DefaultSaveType = () => _settings.DefaultSaveFormat;
            document.Fonts = _settings.ToFonts(SkiaCanvasRenderer.HasFamily);
            document.SupportFolders = _settings.SupportSearchFolders;
            CadCommands.ReloadPgp(file.Session);
            document.PlotStyleFolder = PlotStyleFolder;
            document.SelectionCycling = _current?.Document?.SelectionCycling ?? _selectionCycling;
            document.FontMissing += OnFontMissing;
            document.Changed += OnDocumentChanged;
            document.ConstraintBars.Changed += OnConstraintBarsChanged;
            document.ActiveViewportChanged += OnActiveViewportChanged;
            document.LayerFilterChanged += OnLayerFilterChanged;
            document.RefEditChanged += OnRefEditChanged;
            WatchReferences(document);
            WatchOleObjects(document);

            // acad.lsp, acaddoc.lsp, the files of the Lisps folder, the Startup Suite of the settings and S::STARTUP; what they write waits in the history until the drawing is shown.
            _lispStartup.StartupSuite.Clear();

            foreach (string startupFile in _settings.LispStartupSuite)
            {
                _lispStartup.StartupSuite.Add(startupFile);
            }

            // vl-registry-* keep the values in a file beside the settings, one for every drawing, rather than in the Windows registry.
            file.Session.Lisp.RegistryFile = Path.Combine(
                Path.GetDirectoryName(
                    Path.GetFullPath(string.IsNullOrEmpty(SettingsPath) ? GlobalSettings.DefaultPath : SettingsPath)
                ),
                "lisp-registry.txt"
            );

            _lispStartup.AcadLspAsDoc =
                file.Session.Remembered.TryGetValue("acadlspasdoc", out double asDoc) && asDoc != 0.0;
            _lispStartup.OnDocumentOpened(file.Session);
            RunPythonStartup(file.Session);
        }

        internal void Say(string line)
        {
            if (_current != null)
            {
                _current.Session.Write(line);
                SyncHistory();
            }
            else
            {
                _saidWithNone.Add(CadTexts.Keep(line));
                History.Add(line);
                Log(new[] { line });
                HistoryAdded++;
                TrimHistory();
                Raise(nameof(RecentHistory));
            }
        }

        /// <summary>
        /// Shows the lines of the drawing now shown in place of those of the one left, as each drawing of AutoCAD 2021 keeps
        /// its own history: one opened again or reloaded starts afresh. What was said while no drawing was shown stays above
        /// the lines of the next one shown.
        /// </summary>
        private void ShowHistoryOf(KnownFile file)
        {
            if (_saidWithNone.Count > 0)
            {
                file.Earlier = _saidWithNone
                    .Skip(Math.Max(0, _saidWithNone.Count - _settings.CommandHistoryLinesKept))
                    .ToArray();
                _saidWithNone.Clear();
            }

            // None of its lines read yet: a drawing opened again or reloaded, whose old lines the screen may still hold.
            if (_historyOf == file && file.Synced > 0)
            {
                return;
            }

            bool first = _historyOf == null;
            _historyOf = file;

            if (first)
            {
                return;
            }

            IReadOnlyList<string> lines = file.Session.History;
            _history.Clear();
            _history.AddRange(file.Earlier);
            _history.AddRange(lines.Skip(Math.Max(0, lines.Count - _settings.CommandHistoryLinesKept)).ToList());
            TrimHistory();
            file.Session.TakeHistoryExtension(out _);

            // Those written while it was not shown are written now.
            for (int i = file.Synced; i < lines.Count; i++)
            {
                Log(new[] { lines[i] });
                HistoryAdded++;
            }

            file.Synced = lines.Count;
            Raise(nameof(RecentHistory));
        }

        private void SyncHistory()
        {
            // A drawing that is current only while a value of it is read or written keeps its lines until it is shown.
            if (_current == null || (_historyOf != null && _current != _historyOf))
            {
                return;
            }

            IReadOnlyList<string> lines = _current.Session.History;

            // A line a routine left open was made longer after it was shown, or lines were taken back that CMDECHO 0 hides: the
            // lines kept are the last ones of the model's.
            if (_current.Session.TakeHistoryExtension(out int extended))
            {
                if (lines.Count < _current.Synced)
                {
                    int taken = _history.RemoveLast(_current.Synced - lines.Count);
                    _said.RemoveRange(_said.Count - Math.Min(taken, _said.Count), Math.Min(taken, _said.Count));
                    HistoryAdded -= taken;
                    _current.Synced = lines.Count;
                }

                int offset = History.Count - _current.Synced;

                for (int i = Math.Max(extended, 0); i < _current.Synced && i < lines.Count; i++)
                {
                    if (offset + i >= 0 && offset + i < History.Count && History[offset + i] != lines[i])
                    {
                        int logged = _said.LastIndexOf(History[offset + i]);

                        if (logged >= 0)
                        {
                            _said[logged] = lines[i];
                        }

                        History[offset + i] = lines[i];
                    }
                }
            }

            if (_current.Synced >= lines.Count)
            {
                return;
            }

            var added = new List<string>(lines.Count - _current.Synced);

            for (int i = _current.Synced; i < lines.Count; i++)
            {
                added.Add(lines[i]);
            }

            // Lines past what the history keeps would be taken off the top again at once, whatever came before them: the windows
            // that show the history are given the last ones only (a DBLIST of 600 objects writes 5 000 lines for a history of 400).
            int past = Math.Max(0, added.Count - _settings.CommandHistoryLinesKept);
            _history.AddRange(past > 0 ? added.GetRange(past, added.Count - past) : added);
            Log(added);
            HistoryAdded += added.Count;

            _current.Synced = lines.Count;
            TrimHistory();
            Raise(nameof(RecentHistory));
            RememberApplications();
        }

        private void OnCodeWrote(object sender, EventArgs e)
        {
            // Lines held back while AutoLISP runs, or another drawing's, are shown where they are now.
            if (_current != null && sender == _current.Session && _deferHistory == 0 && !_current.Session.IsPumpingLisp)
            {
                SyncHistory();
            }
        }

        private void OnPromptChanged(object sender, EventArgs e)
        {
            if (_current == null || sender != _current.Session)
            {
                return;
            }

            // An object snap taken for one point (END typed, the Shift+right-click menu) ends with the prompt it was taken at.
            _current.Session.SnapOverride = null;
            FollowPromptSnap();

            if (_deferHistory > 0 || _current.Session.IsPumpingLisp)
            {
                _historyDirty = true;
            }
            else
            {
                _historyDirty = false;
                SyncHistory();
            }

            SyncStatusBarControls();
            Raise(nameof(Prompt));
            Raise(nameof(IsCommandRunning));
            Raise(nameof(PromptTakesSpaces));
            RaiseUndoRedoCommands();

            // The session keeps a command typed as _.ZOOM as .ZOOM, so Enter repeats it as typed: the name is read without them.
            string lastCommand = WithoutCommandPrefixes(_current.Session.LastCommandName);

            // ZOOM and PAN move the view; a view the user moved is no longer refitted to a new canvas size.
            if (!_current.Session.IsRunning && (lastCommand == "ZOOM" || lastCommand == "PAN"))
            {
                NotifyViewChangedByUser();
            }

            // A UCS changed is a change of the drawing, as in AutoCAD, though not a step of undo: the title and the list show it.
            if (!_current.Session.IsRunning && lastCommand == "UCS")
            {
                RaiseModified();
            }

            // REVCLOUD's shortest and longest arc, ARRAYASSOCIATIVITY, PLOTTRANSPARENCYOVERRIDE and registry-stored system variables are kept between sessions, as AutoCAD keeps them.
            KeepRevcloudLengths(_current.Session);
            KeepArrayAssociativity(_current.Session);
            KeepLayerIsolate(_current.Session);
            KeepPlotTransparencyOverride(_current.Session);
            KeepAppVariables(_current.Session);

            // LAYOUT Set shows another space from the command line: the tabs follow, as a tab clicked.
            SyncActiveSpaceTab();

            SyncInPlace();
            SyncTableCell();
            SyncBlockEditor();
            SyncHatchTab();

            if (
                _calcWaiting != null
                && (
                    _current != _calcWaitingFile
                    || !_current.Session.IsRunning
                    || _current.Session.Current?.Name != "CAL"
                )
            )
            {
                ClearCalcWaiting();
            }

            Revision++;

            // PICKSTYLE typed or switched by its key: Group Selection follows. A split button's option answers its prompt.
            Raise(nameof(IsGroupSelectionOn));
            RaiseRibbonSettings();
            AnswerPendingOption();
        }

        /// <summary>
        /// Gives the object snaps what the prompt of the drawing shown holds for the point it asks: after a new prompt, and as
        /// another drawing is shown, whose command may be waiting for a point, with the snap it took for that point.
        /// </summary>
        private void FollowPromptSnap()
        {
            // The points acquired for tracking and the object clicked first for an apparent intersection end with the prompt.
            // The temporary track points (TT) given for the point asked stay acquired until it is given.
            Snap.Override = _current.Session.SnapOverride;
            Snap.CustomOverride = _current.Session.CustomSnapOverride;
            Snap.ClearAcquired();

            // POLARMODE 1 counts the polar angles from the last segment drawn, a line of the LINE running among them.
            Snap.LastSegment = _current.Session.LastSegment;

            // <30 typed at a point prompt holds the cursor on that angle from the base point until the point is given.
            Snap.AngleOverride = _current.Session.AngleOverride;

            foreach (GeoPoint2 tracked in _current.Session.TemporaryTrackPoints)
            {
                Snap.AcquireTrackPoint(tracked);
            }
        }

        /// <summary>
        /// Gets or sets how the window shows the text of AutoLISP's <c>alert</c>: a message box with an OK button, which
        /// returns when it is closed. Null, as it is until set, leaves the request to the session, which writes the text into
        /// the command history.
        /// </summary>
        public Action<string> ShowAlert { get; set; }

        /// <summary>
        /// Gets or sets how the window shows the file dialog of AutoLISP's <c>getfiled</c>: an open dialog, or a save dialog
        /// where the request's flag 1 is set, returning the path the user chose, or null when the user cancelled. Null, as it
        /// is until set, leaves the request unanswered, so that <c>getfiled</c> gives nil.
        /// </summary>
        public Func<CadGetFileRequest, string> AskGetFile { get; set; }

        /// <summary>
        /// Gets or sets how the window shows the dialog a tool asks for with TOOLPICK, on the drawing it belongs to. Null, as
        /// it is until set, leaves the request unanswered.
        /// </summary>
        internal Action<CadToolPick, CadDocument> AskToolPick { get; set; }

        private IDclHost _dclHost;

        /// <summary>
        /// Gets whether a modal dialog of any open drawing is up (a style dialog, BATTMAN, FIND: <c>InDialog</c>), or a question
        /// about closing a drawing or the app (Save changes?), which the Remote channel treats as it does a DCL dialog: work
        /// sent from another thread is refused, "busy". Work let through would run in the question's message loop and could
        /// close the drawing the question is about.
        /// </summary>
        internal bool IsModalDialogUp =>
            _closeQuestions > 0 || _files.Values.Any(f => f.Document != null && f.Document.IsInDialog);

        /// <summary>
        /// Gets whether a routine of any open drawing waits in <c>start_dialog</c>: a DCL dialog is up, modal to the whole app. Read
        /// on the window's thread, which the dialog's pushed frame keeps running, by the work sent from other threads.
        /// </summary>
        internal bool IsDclDialogUp => _files.Values.Any(f => f.Session != null && f.Session.HasDclDialogUp);

        /// <summary>
        /// Gets or sets what shows the DCL dialogs of AutoLISP's <c>new_dialog</c> and <c>start_dialog</c>, given to the session
        /// of every drawing, the ones open now and the ones opened later. Null, as it is until set, makes <c>new_dialog</c> give
        /// nil, as AutoCAD's console does.
        /// </summary>
        internal IDclHost DclHost
        {
            get => _dclHost;
            set
            {
                _dclHost = value;

                foreach (KnownFile file in _files.Values.Where(f => f.Session != null))
                {
                    file.Session.DclHost = value;
                }
            }
        }

        private void OnUiRequested(object sender, CadUiRequestEventArgs e)
        {
            if (_historyDirty && e.Name != "SSMSTATE")
            {
                _historyDirty = false;
                SyncHistory();
            }

            switch (e.Name)
            {
                case "GETFILED":
                    if (AskGetFile != null && e.GetFile != null)
                    {
                        string start = e.GetFile.DefaultName;

                        if (!string.IsNullOrWhiteSpace(start) && !CadShareProbe.Shared.Answers(start))
                        {
                            Say(CadShareProbe.Shared.Silence(start));
                        }

                        e.Answer = AskGetFile(e.GetFile);
                        e.Handled = true;
                    }

                    break;
                case "TOOLPICK":
                    if (AskToolPick != null && e.Payload is CadToolPick pick)
                    {
                        AskToolPick(pick, e.Document);
                        e.Handled = true;
                    }

                    break;
                case "ALERT":
                    if (ShowAlert != null)
                    {
                        ShowAlert(e.Payload as string ?? string.Empty);
                        e.Handled = true;
                    }

                    break;
                case "PROPERTIES":
                    IsPropertiesPanelShown = true;
                    PropertiesRequested?.Invoke(this, EventArgs.Empty);
                    e.Handled = true;
                    break;
                case "LAYER":
                    OpenLayerManager(LayerManagerOpenedFromRibbon);
                    e.Handled = true;
                    break;
                case "LAYERCLOSE":
                    CloseLayerManager();
                    e.Handled = true;
                    break;
                case "COLOR":
                    // COLOR: the Select Color dialog for the colour of new objects, once the command has ended; with no
                    // dialog to show, the command asks -COLOR's prompt.
                    if (PickColor != null)
                    {
                        _afterCommand = PickCurrentColor;
                        e.Handled = true;
                    }

                    break;
                case "ACADCOLORDLG":
                    // acad_colordlg and acad_truecolordlg: Select Color on the colour the routine gave; the index chosen is the
                    // answer (a true colour as 420: and its value, for acad_truecolordlg), none for Cancel and for a true colour
                    // acad_colordlg cannot give.
                    if (PickColor != null && e.ColorDialog != null)
                    {
                        CadColorDialogRequest request = e.ColorDialog;
                        DxfColor start =
                            request.TrueColor is int rgb
                                ? DxfColor.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb)
                            : request.ColorNumber == 256 ? DxfColor.ByLayer
                            : request.ColorNumber == 0 ? DxfColor.ByBlock
                            : DxfColor.FromColorIndex(DxfColorMethod.ByAci, (short)request.ColorNumber);
                        var dialog = new SelectColorViewModel(start, request.OffersByLayerAndByBlock);

                        if (PickColor(dialog))
                        {
                            if (!dialog.Color.IsByColor)
                            {
                                e.Answer = (
                                    dialog.Color.IsByLayer ? 256
                                    : dialog.Color.IsByBlock ? 0
                                    : dialog.Color.ColorIndex
                                ).ToString(CultureInfo.InvariantCulture);
                            }
                            else if (request.OffersTrueColor)
                            {
                                e.Answer =
                                    CadColorDialogRequest.TrueColorAnswer
                                    + (
                                        (dialog.Color.Red << 16) | (dialog.Color.Green << 8) | dialog.Color.Blue
                                    ).ToString(CultureInfo.InvariantCulture);
                            }
                        }

                        e.Handled = true;
                    }

                    break;
                case "SYSVDLG":
                    OnSystemVariablesRequested(e);
                    break;
                case "OPTIONS":
                    if (_settingsRequested != null)
                    {
                        RequestSettings(null);
                    }
                    else
                    {
                        ((CadCommandSession)sender).Write(CadTexts.Get("ui.main.options-is-shown-by-the-window"));
                    }

                    e.Handled = true;
                    break;
                case "QSAVE":
                    if (SaveAsRequested != null)
                    {
                        SaveAsRequested(this, EventArgs.Empty);
                        e.Handled = true;
                    }

                    break;
                case "SAVEAS":
                    if (e.Payload is CadExportJob typed)
                    {
                        // FILEDIA 0: the file and type typed at SAVEAS's questions, saved once the command has ended.
                        _afterCommand = () => SaveAs(typed.FileName, typed.FileType, null, typed.DxfOptions);
                        e.Handled = true;
                    }
                    else if (e.Payload is CadTemplateOptionsRequest asTemplate)
                    {
                        // FILEDIA 0: SAVEAS Template with the file, description and measurement typed, saved as a template.
                        _afterCommand = () => SaveAs(asTemplate.FileName, CadExportJob.Template, asTemplate);
                        e.Handled = true;
                    }
                    else if (SaveAsRequested != null)
                    {
                        _afterCommand = () => SaveAsRequested?.Invoke(this, EventArgs.Empty);
                        e.Handled = true;
                    }

                    break;
                case "SAVE":
                    if (SaveAsRequested != null)
                    {
                        _afterCommand = AskForSaveCopy;
                        e.Handled = true;
                    }

                    break;
                case "ACTIVEXSAVEAS":
                    if (e.Payload is CadExportJob routine)
                    {
                        // vla-SaveAs: saved now, the routine still running, with no question; why not is the answer.
                        KnownFile asking = _files.Values.FirstOrDefault(f => f.Session == sender);

                        if (asking != null)
                        {
                            long said = HistoryAdded;
                            e.Answer = SaveAs(routine.FileName, routine.FileType, null, null, asking)
                                ? null
                                : SaidSince(said, CadTexts.Get("ui.main.the-drawing-could-not-be-saved"));
                            e.Handled = true;
                        }
                    }

                    break;
                case "RECOVER":
                    ShowRecovered(e);
                    break;
                case "LINETYPE":
                case "HATCHSETTINGS":
                case "HATCHEDIT":
                    OnHatchOrLinetypeRequested(e);
                    break;
                case "STYLE":
                case "DIMSTYLE":
                case "TABLESTYLE":
                case "MLEADERSTYLE":
                    OnStyleRequest(e);
                    break;
                case "DATALINK":
                case "DATAEXTRACTION":
                    OnDataLinksRequested(e);
                    break;
                case "TABLE":
                    OnInsertTableRequested(e);
                    break;
                case "PTYPE":
                    OnPointStyleRequested(e);
                    break;
                case "BEDIT":
                case "BSAVEAS":
                case "BCLOSE":
                case "BVSTATE":
                case "BAUTHORPALETTE":
                case "BTESTBLOCK":
                case "BATTORDER":
                case "BLOOKUPTABLE":
                case "BTABLE":
                case "BCYCLEORDER":
                    OnBlockEditorRequested(e);
                    break;
                case "BLOCKSPALETTE":
                case "BLOCKSPALETTECLOSE":
                    OnBlocksPaletteRequested(e);
                    break;
                case "BLOCK":
                case "INSERT":
                case "WBLOCK":
                case "ATTDEF":
                case "TEXTEDIT":
                case "EATTEDIT":
                case "REDEFINE":
                    OnBlockRequested((CadCommandSession)sender, e);
                    break;
                case "BATTMAN":
                case "ATTDIA":
                case "PURGE":
                case "PURGEITEM":
                case "CLASSICGROUP":
                case "LAYERSTATE":
                case "SCALELISTEDIT":
                case "QLEADER":
                case "TOLERANCE":
                case "FIELD":
                    OnManagerRequested(e);
                    break;
                case "VIEW":
                case "UNITS":
                    OnViewsRequested(e);
                    break;
                case "DWGPROPS":
                case "HYPERLINK":
                case "DIMINSPECT":
                    OnMisc2Requested(e);
                    break;
                case "UCSMAN":
                    OnUcsManagerRequested(e);
                    break;
                case "PASTESPEC":
                    OnPasteSpecialRequested(e);
                    break;
                case "MATCHPROP":
                    OnMatchPropRequested(sender, e);
                    break;
                case "SELECTSIMILAR":
                    OnSelectSimilarRequested(e);
                    break;
                case "TEXTSCR":
                    OnTextWindowRequested(e);
                    break;
                case "HELP":
                    OnHelpRequested(e);
                    break;
                case "CHECKUPDATES":
                    OnCheckForUpdatesRequested(e);
                    break;
                case "ABOUT":
                    OnAboutRequested(e);
                    break;
                case "LAYOUTWIZARD":
                    OnLayoutWizardRequested(e);
                    break;
                case "GRAPHSCR":
                    OnGraphScreenRequested(e);
                    break;
                case "CONSTRAINTSETTINGS":
                    OnConstraintSettingsRequested(e);
                    break;
                case "PARAMETERS":
                    OnParametersRequested(e);
                    break;
                case "OVERKILL":
                    OnOverkillRequested(e);
                    break;
                case "STYLESMANAGER":
                    OnPlotStylesRequested(e);
                    break;
                case "PLOTSTYLE":
                    OnPlotStyleRequested(e);
                    break;
                case "PLOT":
                case "PAGESETUP":
                    OnPlotRequested(sender, e);
                    break;
                case "PREVIEW":
                    OnPreviewRequested(sender, e);
                    break;
                case "PUBLISH":
                case "-PUBLISH":
                    OnPublishRequested(sender, e);
                    break;
                case "PUBLISHTOOL":
                    OnToolPublishRequested(sender, e);
                    break;
                case "ETRANSMIT":
                    OnEtransmitRequested(e);
                    break;
                case "ETRANSMITSETUPS":
                    OnEtransmitSetupsRequested(e);
                    break;
                case "ETRANSMITRUN":
                    OnStoppableRunRequested(e, CadTexts.Get("ui.main.creating-the-transmittal"));
                    break;
                case "STLOUTRUN":
                    OnStoppableRunRequested(e, CadTexts.Get("ui.main.writing-the-stl-file"));
                    break;
                case "LONGRUN":
                    OnLongRunRequested(e);
                    break;
                case "PDFIMPORTRUN":
                    OnPdfImportRunRequested(e);
                    break;
                case "-PLOT":
                    OnPlotFileRequested(sender, e);
                    break;
                case "PLOTPRINTERS":
                    OnPlotPrintersRequested(e);
                    break;
                case "PLOTOUTPUT":
                case "PLOTPREVIEW":
                    OnPlotPagesRequested(e);
                    break;
                case "PNGOUT":
                case "JPGOUT":
                case "BMPOUT":
                    OnImageFileRequested(e);
                    break;
                case "EXPORT":
                case "-EXPORT":
                case "TABLEEXPORT":
                case "IMPORT":
                case "WMFIN":
                case "WMFOUT":
                case "PSOUT":
                case "STLOUT":
                case "SVGOUT":
                case "DXFOUT":
                    OnExportFileRequested(e);
                    break;
                case "EXPORTPDF":
                    OnExportPdfRequested(e);
                    break;
                case "OPENINVIEWER":
                    OnOpenInViewerRequested(e);
                    break;
                case "OPENDOCUMENT":
                    OnOpenDocumentRequested(e);
                    break;
                case "INSERTOBJ":
                    OnInsertObjectRequested(e);
                    break;
                case "QSELECT":
                    OnQuickSelectRequested(e);
                    break;
                case "VPORTS":
                case "FILTER":
                case "QUICKCALC":
                case "CAL":
                case "QUICKPROPERTIES":
                    OnViewUtilityRequested(e);
                    break;
                case "FIND":
                    OnFindRequested(e);
                    break;
                case "RENAME":
                case "LWEIGHT":
                case "SPELL":
                case "BOUNDARY":
                    OnRoundTwoDialogRequested(e);
                    break;
                case "MLSTYLE":
                case "MLEDIT":
                case "PLOTSTAMP":
                case "IMAGEADJUST":
                case "ATTEXT":
                case "XBIND":
                    OnDialogsFiveRequested(e);
                    break;
                case "OBJECTSCALE":
                    OnObjectScaleRequested(e);
                    break;
                case "REFEDIT":
                    OnReferenceEditRequested(e);
                    break;
                case "LAYOUT":
                    OnLayoutTemplateRequested(e);
                    break;
                case "XREF":
                case "XOPEN":
                case "XATTACH":
                case "IMAGEATTACH":
                case "PDFATTACH":
                case "PDFLAYERS":
                case "PDFIMPORT":
                case "PDFIMPORTSETTINGS":
                    OnXrefRequested(e);
                    break;
                case "STANDARDS":
                case "CHECKSTANDARDS":
                    OnStandardsRequested(e);
                    break;
                case "LAYWALK":
                case "LAYTRANS":
                case "ADCENTER":
                case "ADCCLOSE":
                    OnLayerToolsRequested(e);
                    break;
                case "TOOLPALETTES":
                case "TOOLPALETTESCLOSE":
                    OnToolPalettesRequested(e);
                    break;
                case "SHEETSET":
                case "SHEETSETHIDE":
                    OnSheetSetRequested(e);
                    break;
                case "OPENSHEETSET":
                case "NEWSHEETSET":
                case "SSMSTATE":
                case "SSLOCATE":
                    OnSheetSetFileRequested(e);
                    break;
            }
        }

        // The rows whose line under the name was left to be worked out since the edits that follow one another began, so that each is
        // told once when they have run: counting the entities of a drawing of 309 000 took 7 ms, at each of 850 edits of one QDIM.
        private readonly List<FileRowViewModel> _detailRows = new List<FileRowViewModel>();
        private bool _detailRaising;

        /// <summary>
        /// Leaves the line under a file's name to be worked out when it is next read, and tells what shows it once the edits that
        /// follow one another have run: the line reads the drawing as it then stands, so what is shown is what it was at each edit.
        /// Where no application is running a message loop to run that later (a view model made with no window), or it is shutting
        /// down, the row is told at once: nothing would ever run it.
        /// </summary>
        private void LeaveDetail(FileRowViewModel row, KnownFile file)
        {
            row.DetailFrom(file.Detail);
            System.Windows.Application application = System.Windows.Application.Current;

            if (application == null || application.Dispatcher.HasShutdownStarted)
            {
                row.RaiseDetail();
                return;
            }

            if (!_detailRows.Contains(row))
            {
                _detailRows.Add(row);
            }

            if (_detailRaising)
            {
                return;
            }

            _detailRaising = true;
            application.Dispatcher.BeginInvoke(
                System.Windows.Threading.DispatcherPriority.Background,
                new Action(() =>
                {
                    _detailRaising = false;
                    FileRowViewModel[] rows = _detailRows.ToArray();
                    _detailRows.Clear();

                    foreach (FileRowViewModel each in rows)
                    {
                        each.RaiseDetail();
                    }
                })
            );
        }

        private void OnDocumentChanged(object sender, CadDocumentChangedEventArgs e)
        {
            KnownFile file = _files.Values.FirstOrDefault(f => f.Document == sender);

            if (file == null)
            {
                return;
            }

            FileRowViewModel row = FileRows.FirstOrDefault(r =>
                string.Equals(r.Path, file.Path, StringComparison.OrdinalIgnoreCase)
            );

            if (row != null)
            {
                CadFileInfo info = file.Info(_extensions);
                row.HasUnsavedChanges = file.Document.IsModified;

                if (info?.Detail != null)
                {
                    row.Detail = info.Detail;
                }
                else
                {
                    LeaveDetail(row, file);
                }

                row.State = StateOf(file, info);
            }

            file.AutosaveDue = e.Kind != CadChangeKind.Saved;

            // Every save ends here, the command line's QSAVE too, which writes the file without the window.
            if (e.Kind == CadChangeKind.Saved)
            {
                // What autosave kept of the file is older than the file now.
                if (file.Document.HasFile)
                {
                    DeleteAutosaveCopies(file.Document.FileName);
                }

                DeleteUntitledAutosaveCopies(file.Document);

                foreach (CadWorkspaceExtension extension in _extensions)
                {
                    extension.DocumentSaved(file.Document, file.Document.FileName);
                }
            }

            if (file != _current)
            {
                return;
            }

            ForgetSelectedGeneral();
            SyncBlockEditor();
            SyncSpaceTabs();
            SyncActiveSpaceTab();
            RaiseUndoRedoCommands();

            if (e.TablesChanged || e.Kind == CadChangeKind.Undo || e.Kind == CadChangeKind.Redo)
            {
                Layers = SortedLayers(file.Document);
            }

            // CLAYER, -LAYER Set and LAYMCUR change the current layer with no table changed, and the box follows too.
            Raise(nameof(CurrentLayer));

            // The drawing read back holds the snap and grid it had then, of model space and of every viewport.
            if (e.Kind == CadChangeKind.Undo || e.Kind == CadChangeKind.Redo || e.Kind == CadChangeKind.Rollback)
            {
                ReloadDrafting();
            }

            RaiseCurrentColor();
            RaiseCurrentLinetype();
            Raise(nameof(CurrentLineweight));
            RaiseStyles();
            UpdateProperties();
            RaiseModified();
            SyncTableCell();
            SyncStatusBarControls();

            if (e.Kind != CadChangeKind.Saved)
            {
                DrawingRevision++;
                Revision++;
            }
        }

        private void RaiseModified()
        {
            Raise(nameof(Title));
            Raise(nameof(HasUnsavedChanges));
            Raise(nameof(StatusText));
            Raise(nameof(StatusNote));

            foreach (FileRowViewModel row in FileRows)
            {
                if (!row.IsHeader && _files.TryGetValue(row.Path, out KnownFile file))
                {
                    row.HasUnsavedChanges = file.Document != null && file.Document.IsModified;
                    row.State = StateOf(file, file.Info(_extensions));
                }
            }

            SyncFileTabs();
        }

        /// <summary>The dot of a file: what its extension says, else edited while it has unsaved changes.</summary>
        private static CadFileState StateOf(KnownFile file, CadFileInfo info)
        {
            if (info != null)
            {
                return info.State;
            }

            return file.Document != null && file.Document.IsModified ? CadFileState.Edited : CadFileState.None;
        }

        private void OnExtensionChanged(object sender, PropertyChangedEventArgs e)
        {
            if (
                e.PropertyName == nameof(CadWorkspaceExtension.IsTabVisible)
                && sender == _selectedTab
                && !_selectedTab.IsTabVisible
            )
            {
                SelectedTab = null;
            }

            if (
                e.PropertyName == nameof(CadWorkspaceExtension.SidePanelContent)
                || e.PropertyName == nameof(CadWorkspaceExtension.IsSidePanelVisible)
            )
            {
                RaiseSidePanel();
            }
        }

        /// <summary>The View group of Properties, shown with nothing selected, read again after the view moved.</summary>
        private void RefreshViewGroup()
        {
            if (_current != null && _current.Document.Selection.Count == 0 && !ShowViewRows())
            {
                UpdateProperties();
            }
        }

        // The View rows of the panel written anew in place, a pan or a zoom changing no other row, where building the whole panel
        // took 30 ms of layout a step. False where the panel has to be built: no View group as the presenter makes it, or an
        // extension or a plugin that writes rows of its own and may follow the view.
        private bool ShowViewRows()
        {
            if (_extensions.Count > 0 || PluginSources().Any(p => p.Host.PropertyProviders.Count > 0))
            {
                return false;
            }

            PropertyGroupViewModel group = PropertyGroups.FirstOrDefault(g => g.Title == "View");
            IReadOnlyList<CadPropertyRow> rows =
                group == null ? null : CadProperties.ViewRows(_current.Document, Space, View);

            if (rows == null || !group.Rows.Select(r => r.Label).SequenceEqual(rows.Select(r => r.Label)))
            {
                return false;
            }

            for (int i = 0; i < rows.Count; i++)
            {
                group.Rows[i].Show(rows[i].Value);
            }

            UpdateQuickProperties();
            RefreshPluginUi();
            return true;
        }

        private void OnToggleChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName != nameof(StatusToggleViewModel.IsOn))
            {
                return;
            }

            ApplyToggles();

            // SNAP, GRID and ORTHO switched are written to the drawing too, as AutoCAD saves SNAPMODE, GRIDMODE and ORTHOMODE with it.
            if (sender is StatusToggleViewModel toggle)
            {
                WriteDraftingToggle(toggle);

                // A switch of the buttons and keys, not of a typed variable, a command or the settings: ORTHO on turns POLAR off and
                // the other way about, and AutoCAD's line is written ("<Ortho on>").
                if (!_settingToggle && !_loadingDrafting)
                {
                    HandleExtraStatusToggle(toggle);
                    bool turnedOff = TurnOffOtherOfOrthoAndPolar(toggle);
                    KeepAutosnap(toggle);
                    TellSwitchedVariables(toggle, turnedOff);
                    SayToggle(toggle);
                }
            }
        }

        /// <summary>
        /// Sets a toggle as a typed variable, a command, the settings or a dialog does: the other of ORTHO and POLAR is left as it
        /// is (ORTHOMODE and the ORTHO command turn POLAR off themselves), and no line is written on the command line (AutoCAD
        /// writes "&lt;Ortho on&gt;" for its keys and buttons only).
        /// </summary>
        /// <param name="toggle">The toggle.</param>
        /// <param name="on">Whether it is on.</param>
        internal void SetToggle(StatusToggleViewModel toggle, bool on)
        {
            bool before = _settingToggle;
            _settingToggle = true;

            try
            {
                toggle.IsOn = on;
            }
            finally
            {
                _settingToggle = before;
            }
        }

        /// <summary>
        /// ORTHO turned on turns POLAR off and POLAR turned on turns ORTHO off, as AutoCAD 2021's Ctrl+O, Ctrl+U, F8, F10 and
        /// ORTHO do (AUTOSNAP 63 to 55 with ORTHOMODE 1); a toggle turned off, or any other, changes nothing.
        /// </summary>
        private bool TurnOffOtherOfOrthoAndPolar(StatusToggleViewModel toggle)
        {
            if (!toggle.IsOn || (toggle.Name != "ORTHO" && toggle.Name != "POLAR"))
            {
                return false;
            }

            StatusToggleViewModel other = FindToggle(toggle.Name == "ORTHO" ? "POLAR" : "ORTHO");

            if (other != null && other.IsOn)
            {
                SetToggle(other, false);
                return true;
            }

            return false;
        }

        /// <summary>
        /// Tells what listens to the variables of the drawing (a tool's <c>Database.SystemVariableChanged</c>, the reactors of
        /// AutoLISP) of those a switch of the status bar or its key sets, as AutoCAD 2021 tells ORTHOMODE for F8: once each,
        /// and both where ORTHO and POLAR turn each other off. A typed variable tells itself.
        /// </summary>
        private void TellSwitchedVariables(StatusToggleViewModel toggle, bool turnedOff)
        {
            CadCommandSession session = _current?.Session;

            if (session == null || !session.HasSysVarObservers)
            {
                return;
            }

            foreach (
                string name in toggle.Name switch
                {
                    "ORTHO" => turnedOff ? new[] { "ORTHOMODE", "AUTOSNAP" } : new[] { "ORTHOMODE" },
                    "POLAR" => turnedOff ? new[] { "AUTOSNAP", "ORTHOMODE" } : new[] { "AUTOSNAP" },
                    "OTRACK" => new[] { "AUTOSNAP" },
                    "OSNAP" => new[] { "OSMODE" },
                    "SNAP" => new[] { "SNAPMODE" },
                    "GRID" => new[] { "GRIDMODE" },
                    "LWT" => new[] { "LWDISPLAY" },
                    "DYN" => new[] { "DYNMODE" },
                    _ => Array.Empty<string>(),
                }
            )
            {
                session.RaiseSysVarChanging(name);
                session.RaiseSysVarChanged(name);
            }
        }

        /// <summary>The line AutoCAD 2021 writes when a key or button switches a toggle: "&lt;Grid on&gt;", "&lt;Polar off&gt;", "&lt;Object Snap Tracking on&gt;".</summary>
        private void SayToggle(StatusToggleViewModel toggle)
        {
            if (_current == null)
            {
                return;
            }

            string name;

            switch (toggle.Name)
            {
                case "GRID":
                    name = CadTexts.Get("ui.main.grid");
                    break;
                case "SNAP":
                    name = CadTexts.Get("ui.main.snap");
                    break;
                case "ORTHO":
                    name = CadTexts.Get("ui.main.ortho");
                    break;
                case "POLAR":
                    name = CadTexts.Get("ui.main.polar");
                    break;
                case "OSNAP":
                    name = CadTexts.Get("ui.main.osnap");
                    break;
                case "OTRACK":
                    name = CadTexts.Get("ui.main.object-snap-tracking");
                    break;
                case "DYN":
                    name = CadTexts.Get("ui.main.dynamic-input");
                    break;
                default:
                    return;
            }

            Say(toggle.IsOn ? CadTexts.Format("ui.main.toggle-on", name) : CadTexts.Format("ui.main.toggle-off", name));
        }

        private void ApplyToggles()
        {
            bool On(string name) => Toggles.First(t => t.Name == name).IsOn;
            Snap.IsOn = On("OSNAP");
            Snap.Ortho = On("ORTHO");
            Snap.Polar = On("POLAR");
            Snap.Tracking = On("OTRACK");
            Snap.GridSnap = On("SNAP");
            Raise(nameof(GridOn));
        }

        private void SetFilter(bool dxf, bool own, bool outOfDate)
        {
            if (_dxfOnly == dxf && _ownOnly == own && _outOfDateOnly == outOfDate)
            {
                return;
            }

            _dxfOnly = dxf;
            _ownOnly = own;
            _outOfDateOnly = outOfDate;
            Raise(nameof(FilterAll));
            Raise(nameof(FilterDxf));
            Raise(nameof(FilterOwn));
            Raise(nameof(FilterOutOfDate));
            RebuildRows();
        }

        // The list is shown: the folders that were to be listed while it was closed are listed now. Closed: no rows.
        private void FillOrEmptyFileList()
        {
            if (_fileListShown)
            {
                var folders = _foldersToList.ToList();
                _foldersToList.Clear();

                foreach (string folder in folders)
                {
                    ListFolder(folder);
                }
            }

            RebuildRows();
        }

        private void ListFolder(string folder)
        {
            // Nothing is read for a list that is closed: the folder is listed when the list is shown.
            if (!_fileListShown)
            {
                if (!string.IsNullOrEmpty(folder) && !_foldersToList.Contains(folder, StringComparer.OrdinalIgnoreCase))
                {
                    _foldersToList.Add(folder);
                }

                return;
            }

            // A folder on a share that does not answer lists nothing this time.
            if (string.IsNullOrEmpty(folder) || !CadShareProbe.Shared.Answers(folder) || !Directory.Exists(folder))
            {
                return;
            }

            string[] found;

            try
            {
                found = Directory.GetFiles(folder, "*.dxf").Concat(Directory.GetFiles(folder, "*.dwg")).ToArray();
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                return;
            }

            foreach (string path in found)
            {
                string full = System.IO.Path.GetFullPath(path);

                // Autosave copies kept beside a file are for recovery, not drawings of the folder.
                if (IsAutosaveCopy(full))
                {
                    continue;
                }

                if (!_files.ContainsKey(full))
                {
                    _files[full] = new KnownFile(full, folder);
                }
            }
        }

        /// <summary>An in-place edit opened or closed on the drawing shown: the Edit Reference panel follows.</summary>
        private void OnRefEditChanged(object sender, EventArgs e)
        {
            if (_current != null && ReferenceEquals(sender, _current.Document))
            {
                Raise(nameof(IsRefEditOpen));
            }
        }

        /// <summary>The layer filter, its inversion or its use for the layer box changed: the box lists the layers again.</summary>
        private void OnLayerFilterChanged(object sender, EventArgs e)
        {
            if (_current != null && ReferenceEquals(sender, _current.Document))
            {
                Layers = SortedLayers(_current.Document);
                Raise(nameof(CurrentLayer));
            }
        }

        private static IReadOnlyList<CadLayerInfo> SortedLayers(CadDocument document)
        {
            var layers = document.ToolbarLayers().ToList();
            layers.Sort(
                (a, b) =>
                {
                    int order = string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
                    return order != 0 ? order : string.CompareOrdinal(a.Name, b.Name);
                }
            );
            return layers;
        }

        private void Show(KnownFile file)
        {
            CadDocument old = _current?.Document;
            bool switches = !ReferenceEquals(old, file.Document);

            if (switches)
            {
                // The words typed in the MTEXT editor of the drawing left are kept, as a click outside the editor keeps them.
                KeepOpenTextEditor();
                AnnounceActivating(old, file.Document);
            }

            // A command of the drawing left, and a form of AutoLISP waiting in it, stay as they are and go on when the drawing is
            // shown again, as AutoCAD keeps each drawing's command.
            if (old != null && old != file.Document)
            {
                old.Selection.Changed -= OnSelectionChanged;
                _pendingOptions.Clear();
                _pendingGate = null;
            }

            if (old != file.Document)
            {
                ClearCalcWaiting();
                HideTableCell();
                file.Document.Selection.Changed += OnSelectionChanged;

                // A drawing that is no longer in front keeps no display list to show its hidden layers from.
                old?.ForgetEarlierDisplays();
            }

            _current = file;
            DismissStandardsNotice();
            WatchStandards(file);
            ShowHistoryOf(file);
            ForgetSelectedGeneral();
            LoadDrafting();

            if (switches)
            {
                FollowPromptSnap();
            }

            ResetSpaceTabTracking(file.Document.CurrentSpace);
            SpaceTabs.Clear();

            foreach (CadSpace space in TabSpaces(file.Document))
            {
                SpaceTabs.Add(new SpaceTabViewModel(space, this) { IsActive = space == file.Document.CurrentSpace });
            }

            Layers = SortedLayers(file.Document);
            RebuildRows();
            Raise(nameof(HasDocument));
            RaiseSpaceTabsLayout();
            RaiseUndoRedoCommands();
            Raise(nameof(IsRefEditOpen));
            Raise(nameof(Document));
            Raise(nameof(Session));
            FollowParametersDocument();
            FollowLayerManagerDocument();
            Raise(nameof(CurrentLayer));
            RaiseCurrentColor();
            RaiseCurrentLinetype();
            Raise(nameof(CurrentLineweight));
            RaiseStyles();
            Raise(nameof(Prompt));
            Raise(nameof(IsCommandRunning));
            RaiseModified();
            RaiseSpace();
            RaiseDocumentCommands();
            Raise(nameof(IsGroupSelectionOn));
            SyncStatusBarControls();
            SyncHistory();
            SyncInPlace();
            SyncTableCell();
            SyncBlockEditor();
            SyncHatchTab();

            if (switches)
            {
                PluginDocuments.RaiseActivated(file.Document);
            }
        }

        private void RaiseUndoRedoCommands() => DelegateCommand.RaiseCanExecuteChanged(UndoCommand, RedoCommand);

        private void RaiseDocumentCommands() =>
            DelegateCommand.RaiseCanExecuteChanged(
                StartCommandCommand,
                _startCommandWithOptionCommand,
                _startRepeatedCommand,
                _propertiesLauncherCommand
            );

        /// <summary>Makes the tab of the space the document shows the active one, where another is: a LAYOUT Set, an undo or a redo of a switch showed another space.</summary>
        private void SyncActiveSpaceTab()
        {
            if (_current == null)
            {
                return;
            }

            CadSpace now = _current.Document.CurrentSpace;

            if (now != _lastActiveSpace)
            {
                TrackPreviousSpace(_lastActiveSpace, now);
            }

            if (!SpaceTabs.Any(t => t.IsActive != (t.Space == now)))
            {
                return;
            }

            foreach (SpaceTabViewModel tab in SpaceTabs)
            {
                tab.IsActive = tab.Space == now;
            }

            RaiseSpace();
        }

        private void RaiseSpace()
        {
            ShowPendingView();
            LoadDrafting();
            _current.Session.View = View;
            SyncLayoutTab();
            Raise(nameof(Space));
            Raise(nameof(View));
            Raise(nameof(Title));
            Raise(nameof(IsModelSpace));
            Raise(nameof(SpaceLabel));
            Raise(nameof(ViewportLabel));
            UpdateProperties();
            Revision++;
        }

        private void OnSelectionChanged(object sender, EventArgs e)
        {
            RaiseSelectedGeneral();
            UpdateProperties();
        }

        /// <summary>
        /// Whether an object may be edited as what it is, by a contextual tab: it has no owner, or its owner takes the edits of it
        /// (<see cref="CadEditRule.Free"/> or <see cref="CadEditRule.Edit"/>). One its owner lets only be moved, or nothing be
        /// done to, as a section's hatch or the circles of a group of bars, opens none, whatever it is made of.
        /// </summary>
        private bool IsEditableAsItsKind(string handle)
        {
            DxfEntity entity = _current.Document.FindEntity(handle);
            CadEditRule rule = entity == null ? CadEditRule.Free : _current.Document.Owners.GetEditRule(entity);
            return rule == CadEditRule.Free || rule == CadEditRule.Edit;
        }

        private void UpdateProperties()
        {
            // Inside the setter of an extension's row the rows are not rebuilt under the row that is being set; CommitExtensionProperty
            // reads them once it is done.
            if (_extensionCommits > 0)
            {
                _propertiesAsked = true;
                return;
            }

            if (_current == null)
            {
                HideArrayTab();
                HideHatchTab();
                HideImageTab();
                HidePdfTab();
                SelectionLabel = string.Empty;
                _kindRows = Array.Empty<CadSelectionKind>();
                SelectionKinds = Array.Empty<string>();
                PropertyGroups = Array.Empty<PropertyGroupViewModel>();
                PropertiesBanner = null;
                UpdateQuickProperties();
                RefreshPluginUi();
                return;
            }

            var handles = _current
                .Document.Selection.Handles.Where(h => _current.Document.FindEntity(h) != null)
                .ToList();
            // PROPOBJLIMIT, Options' Object limit for Properties palette.
            int limit = _settings.SavedWhole("PROPOBJLIMIT", 25000);
            bool over = limit > 0 && handles.Count > limit;

            // Over the limit the handles are neither sorted nor joined, 60 ms for 100,000, unless the Image or the PDF
            // Underlay tab may show for them, which keeps them in order.
            if (
                !over
                || _current.Document.FindEntity(handles[0]) is DxfRasterImage
                || _current.Document.FindEntity(handles[0]) is DxfPdfUnderlay
            )
            {
                handles.Sort(StringComparer.OrdinalIgnoreCase);
            }

            SyncArrayTab(handles);
            SyncHatchTab();
            SyncImageTab(handles);
            SyncPdfTab(handles);

            // A selection of more objects than the limit shows its count and no properties, as AutoCAD's does, and no row to
            // set the defaults of new objects through; the objects are not looked over.
            if (over)
            {
                _kindSelection = null;
                ShowOverLimit(handles.Count, limit);
                return;
            }

            // The selection box lists the kinds of object selected; with one chosen, its objects alone are shown and edited, the
            // drawing's selection staying whole. Another selection returns the box to All; so does a kind no longer selected.
            string selection = string.Join("|", handles);

            if (!string.Equals(selection, _kindSelection, StringComparison.Ordinal))
            {
                _kindSelection = selection;
                _kindName = null;
            }

            IReadOnlyList<CadSelectionKind> kinds = CadProperties.Kinds(_current.Document, handles);
            CadSelectionKind kindChosen = kinds.FirstOrDefault(k => k.Name == _kindName) ?? kinds.FirstOrDefault();
            _kindName = kindChosen?.Name;
            List<string> shown = kindChosen == null ? handles : kindChosen.Handles.ToList();
            // In the Block Editor a parameter or an action selected shows its own properties, as AutoCAD's palette does.
            CadAuthoringElement element = null;

            if (handles.Count == 0 && _current.Document.BlockEditor != null)
            {
                var chosen = _current.Document.Selection.Handles.ToList();
                chosen.Sort(StringComparer.OrdinalIgnoreCase);

                foreach (string handle in chosen)
                {
                    element = _current.Document.BlockEditor.ElementOf(handle);

                    if (element != null)
                    {
                        break;
                    }
                }
            }

            CadSelectionInfo info =
                element != null
                    ? CadBlockAuthoring.Describe(element)
                    : CadProperties.Describe(_current.Document, Space, shown, View);
            string banner = null;

            foreach (CadWorkspaceExtension extension in _extensions)
            {
                // An extension that throws says nothing: the rows stand as the presenter and the others made them.
                try
                {
                    info = extension.DescribeSelection(_current.Document, shown, info, out string said) ?? info;
                    banner = said ?? banner;
                }
                catch (Exception exception) when (!(exception is OutOfMemoryException))
                {
                    GeometryHelperLog.Warn(
                        "MainViewModel: the rows of the extension " + extension.GetType().Name + " were not read.",
                        exception
                    );
                }
            }

            info = DescribeByPlugins(info, shown, ref banner);

            // Where the box's text is not that of a row (nothing selected, an element of the Block Editor, an extension's own
            // words), the list is that one row.
            if (kindChosen == null || kindChosen.Label != info.Label)
            {
                kinds = new[] { new CadSelectionKind(null, info.Label, shown) };
            }

            _kindRows = kinds;
            List<string> labels = kinds.Select(k => k.Label).ToList();

            if (!labels.SequenceEqual(_selectionKinds))
            {
                SelectionKinds = labels;
            }

            PropertiesBanner = banner;
            var groups = new List<PropertyGroupViewModel>();
            int byLayer = LayerSwatch(info);

            foreach (CadPropertyGroup group in info.Groups)
            {
                var rows = new List<PropertyRowViewModel>();

                foreach (CadPropertyRow row in group.Rows)
                {
                    // A row an extension or a plugin gave a setter is changed by it, as the presenter's own rows are by the editor.
                    if (row.Setter != null)
                    {
                        rows.Add(SetterRow(row, byLayer));
                        continue;
                    }

                    if (element != null)
                    {
                        string target = element.Handle;
                        rows.Add(
                            new PropertyRowViewModel(row, row.Choices, (r, text) =>
                                CommitElementProperty(target, r.Label, text)
                            )
                        );
                        continue;
                    }

                    // A dynamic block's property is set by its name, whatever it is named, through its own lists.
                    if (group.Title == CadProperties.CustomGroup)
                    {
                        rows.Add(
                            new PropertyRowViewModel(row, row.Choices, (r, text) =>
                                CommitCustomProperty(shown, r.Label, text)
                            )
                        );
                        continue;
                    }

                    // An MTEXT's contents are edited in its editor, as the palette's button opens it.
                    IReadOnlyList<string> options =
                        row.Label == "Contents" && info.Label == "MText (1)"
                            ? new[] { EditMTextOption }
                            : OptionsOf(row.Label) ?? row.Choices;
                    rows.Add(
                        new PropertyRowViewModel(
                            row,
                            options,
                            (r, text) => CommitProperty(shown, r.Label, text),
                            isColor: IsColorOptions(options) || row.Kind == CadPropertyKind.Color,
                            byLayerRgb: byLayer,
                            pick: shown.Count > 0 && CadPropertyEditor.PointName(row.Label) != null
                                ? r => PickPropertyPoint(shown, group, r)
                                : (Action<CadPropertyRow>)null,
                            canPick: () => !IsCommandRunning
                        )
                        {
                            PickAgainChanges = () => AnyDimensionOverridden(shown),
                        }
                    );
                }

                groups.Add(new PropertyGroupViewModel(group.Title, rows));
            }

            SelectionLabel = info.Label;
            PropertyGroups = groups;
            Raise(nameof(IsPickAddOn));
            RaiseViewportScale();
            UpdateQuickProperties();
            RefreshPluginUi();
        }

        /// <summary>
        /// The palette for a selection of more objects than PROPOBJLIMIT lets it show the properties of: the count in the selection
        /// box and the banner, and no row at all, so that nothing is set through it.
        /// </summary>
        private void ShowOverLimit(int count, int limit)
        {
            string label = CadTexts.Format("ui.main.objects-selected", count.ToString(CultureInfo.InvariantCulture));
            _kindName = null;
            _kindRows = new[] { new CadSelectionKind(null, label, new List<string>()) };
            SelectionKinds = new[] { label };
            PropertiesBanner = CadTexts.Format(
                "ui.main.the-limit-for-the-properties-palette",
                limit.ToString(CultureInfo.InvariantCulture)
            );
            SelectionLabel = label;
            PropertyGroups = Array.Empty<PropertyGroupViewModel>();
            Raise(nameof(IsPickAddOn));
            RaiseViewportScale();
            UpdateQuickProperties();
            RefreshPluginUi();
        }

        /// <summary>
        /// The colour a colour of ByLayer is drawn in, as AutoCAD 2021 draws it: that of the layer the objects shown are on (the
        /// layer the Layer row says, the current layer with nothing selected), white where they are on more than one.
        /// </summary>
        private int LayerSwatch(CadSelectionInfo info)
        {
            string name = info.Groups.SelectMany(g => g.Rows).FirstOrDefault(r => r.Label == "Layer")?.Value
                ?? _current.Document.Database.Clayer;

            return name == CadPropertyRow.VariesText
                ? 0xFFFFFF
                : _layers.FirstOrDefault(l => string.Equals(l.Name, name, StringComparison.OrdinalIgnoreCase))?.Rgb
                    ?? 0xFFFFFF;
        }

        private static bool IsColorOptions(IReadOnlyList<string> options) =>
            ReferenceEquals(options, ColorOptions)
            || ReferenceEquals(options, BackgroundColorOptions)
            || ReferenceEquals(options, FillColorOptions);

        /// <summary>The values a row's drop-down offers: the layers, the colours by name, the linetypes, AutoCAD's lineweights, a viewport's standard scales and Yes or No for its display locked.</summary>
        private IReadOnlyList<string> OptionsOf(string label)
        {
            switch (label)
            {
                case "Layer":
                    return _layers.Select(l => l.Name).ToList();
                case "Color":
                case "Dim line color":
                case "Ext line color":
                case "Text color":
                case "Leader color":
                case "Block color":
                    return ColorOptions;
                case "Fill color":
                    return FillColorOptions;
                case "Background color":
                    return BackgroundColorOptions;
                case "Linetype":
                case "Dim line linetype":
                case "Ext line 1 linetype":
                case "Ext line 2 linetype":
                    var linetypes = new List<string> { "ByLayer", "ByBlock" };

                    foreach (DxfLinetypeTableRecord linetype in _current.Document.Database.LinetypeTable)
                    {
                        if (!linetypes.Contains(linetype.Name, StringComparer.OrdinalIgnoreCase))
                        {
                            linetypes.Add(linetype.Name);
                        }
                    }

                    return linetypes;
                case "Lineweight":
                case "Dim line lineweight":
                case "Ext line lineweight":
                case "Leader lineweight":
                    return WeightOptions;
                case "Standard scale":
                    return CadViewports.StandardScales;
                case "Display locked":
                    return new[] { CadTexts.Get("ui.main.yes"), CadTexts.Get("ui.main.no") };
                default:
                    return null;
            }
        }

        /// <summary>
        /// Gives the text typed or chosen in a row an extension made to its setter. A refusal, or an exception the setter threw, is
        /// written on the command line and the row goes back to its value; where the change was made the rows are read again.
        /// </summary>
        private bool CommitExtensionProperty(CadPropertyRow row, string text) =>
            CommitExtensionProperty(row, () => row.Setter(text));

        private bool CommitExtensionProperty(CadPropertyRow row, Func<string> set)
        {
            string refusal;
            _extensionCommits++;

            try
            {
                refusal = set();
            }
            catch (Exception exception) when (!(exception is OutOfMemoryException))
            {
                GeometryHelperLog.Warn(
                    "MainViewModel: the row " + row.Label + " of an extension was not set.",
                    exception
                );
                refusal = exception.Message.Split('\n')[0].Trim();
            }
            finally
            {
                _extensionCommits--;
            }

            // The setter may have made the extension ask for its rows again (RefreshFromExtensions) while the row it was called
            // from is still in its own setter; that asking was put off, and the rows are read once, here, after it.
            bool asked = _propertiesAsked;
            _propertiesAsked = false;

            if (refusal != null)
            {
                Say(refusal);

                if (asked)
                {
                    UpdateProperties();
                }

                return false;
            }

            UpdateProperties();
            return true;
        }

        /// <summary>Sets a row of a parameter's or an action's properties in the Block Editor, one undo step; says why where it is refused.</summary>
        private bool CommitElementProperty(string handle, string label, string text)
        {
            if (_current == null)
            {
                return false;
            }

            CadEditResult result = CadBlockAuthoring.SetProperty(_current.Document, handle, label, text);

            if (!result.Succeeded)
            {
                Say(result.Message);
            }

            return result.Succeeded;
        }

        private bool AnyDimensionOverridden(IReadOnlyCollection<string> handles) =>
            handles.Any(handle =>
                Document?.FindEntity(handle) is DxfDimension dimension
                && CadCommands.TryFindDstyleBlock(dimension.GetXDataForApplication("ACAD"), out int open, out int close)
                && close > open + 1
            );

        private bool CommitProperty(IReadOnlyCollection<string> handles, string label, string text)
        {
            if (_current == null)
            {
                return false;
            }

            if (text == SelectColorOption && IsColorOptions(OptionsOf(label)))
            {
                return PickPropertyColor(handles, label);
            }

            if (label == "Contents" && text == EditMTextOption)
            {
                if (handles.Count == 1)
                {
                    EditTextAt(handles.First());
                }

                return false;
            }

            CadEditResult result = SetOnOpenLayers(handles, label, text);

            if (!result.Succeeded)
            {
                Say(result.Message);
            }

            return result.Succeeded;
        }

        /// <summary>
        /// The pick-point button of a coordinate of the presenter's own Properties (Center X of a circle, Start Y of a line,
        /// Position Z of a text, Vertex X of a polyline): asks "Pick a point in the drawing:" (<see cref="StartPointPick"/>) with a
        /// rubber band from the point the rows of the group show, where the selection has one, and sets X and Y of the point of
        /// every object selected to the one picked, as one undo step, Z as each had it (<see cref="CadPropertyEditor.SetPoint"/>).
        /// A refusal is written on the command line.
        /// </summary>
        private void PickPropertyPoint(IReadOnlyCollection<string> handles, CadPropertyGroup group, CadPropertyRow row)
        {
            string name = CadPropertyEditor.PointName(row.Label);
            GeoPoint2? from = null;

            // The point is read from the rows shown, to the precision they have; the centres of two circles that differ give none.
            if (
                TryReadCoordinate(group, name + " X", out double x)
                && TryReadCoordinate(group, name + " Y", out double y)
            )
            {
                from = new GeoPoint2(x, y);
            }

            StartPointPick(from, picked =>
            {
                CadEditResult result = CadPropertyEditor.SetPoint(_current.Document, handles, row.Label, picked);

                if (!result.Succeeded)
                {
                    Say(result.Message);
                }
            });
        }

        private bool TryReadCoordinate(CadPropertyGroup group, string label, out double value)
        {
            CadPropertyRow row = group.Rows.FirstOrDefault(r => r.Label == label);
            value = 0.0;
            return row != null && CadUnits.TryLength(row.Value, _current.Document.Database.Lunits, out value);
        }

        /// <summary>
        /// "Select Color..." of a colour row: AutoCAD's Select Color dialog on the colour of the selection, ByLayer and ByBlock
        /// offered, and the colour chosen given to it as one undo step. The row shows the colour the selection then has.
        /// </summary>
        private bool PickPropertyColor(IReadOnlyCollection<string> handles, string label)
        {
            PropertyRowViewModel row = PropertyGroups.SelectMany(g => g.Rows).FirstOrDefault(r => r.Label == label);

            // The row already holds "Select Color..." while it is committed: the dialog starts from the colour the row had before,
            // which is the selection's, and OK with that colour unchanged writes nothing.
            SelectColorViewModel.TryParse(row?.ValueBeforeEdit ?? row?.Value, out DxfColor old);
            var dialog = new SelectColorViewModel(old ?? DxfColor.ByLayer, true);

            if (PickColor == null)
            {
                Say(CadTexts.Get("ui.main.the-select-color-dialog-is-shown"));
            }
            else if (PickColor(dialog) && (old == null || !dialog.Color.Equals(old)))
            {
                CadEditResult result = SetOnOpenLayers(handles, label, dialog.Color.ToString());

                if (!result.Succeeded)
                {
                    Say(result.Message);
                }
            }

            return false;
        }

        private void RebuildRows()
        {
            FileRows.Clear();

            // No rows for a list that is closed; the rows selected stay selected for when it is shown.
            if (!_fileListShown)
            {
                SyncFileTabs();
                Raise(nameof(IsStartShown));
                return;
            }

            bool openOnly = _settings.DrawingsShowOpenOnly;
            var matching = Shown()
                .Select(f => (File: f, Info: f.Info(_extensions)))
                .Where(item =>
                {
                    KnownFile f = item.File;
                    CadFileInfo info = item.Info;
                    return (!_dxfOnly || (f.IsDxf && info == null))
                        && (!_ownOnly || info != null)
                        && (!_outOfDateOnly || info?.State == CadFileState.OutOfDate)
                        && (
                            _searchText.Length == 0
                            || (info?.Label ?? f.Name).IndexOf(_searchText, StringComparison.OrdinalIgnoreCase) >= 0
                            || (info?.Detail ?? string.Empty).IndexOf(_searchText, StringComparison.OrdinalIgnoreCase)
                                >= 0
                        );
                });

            foreach (var group in Grouped(matching))
            {
                string key = group.Key.Substring(1);
                // A folder of plain files is headed by what they are: "· DWG", "· DXF", or "· DWG/DXF" for both.
                string kinds = string.Join(
                    "/",
                    group.Value.Select(f => f.File.Kind).Distinct().OrderBy(k => k, StringComparer.Ordinal)
                );
                FileRows.Add(
                    new FileRowViewModel(
                        true,
                        group.Key == NotSavedKey ? CadTexts.Get("ui.main.not-saved")
                            : group.Key[0] == '0' ? key + " · " + kinds
                            : key,
                        null,
                        null
                    )
                );

                foreach (var item in group.Value)
                {
                    FileRows.Add(
                        new FileRowViewModel(
                            false,
                            item.Info?.Label ?? item.File.Name,
                            item.File.Path,
                            item.Info?.Detail ?? item.File.Detail()
                        )
                        {
                            IsCurrent = item.File == _current,
                            HasUnsavedChanges = item.File.Document != null && item.File.Document.IsModified,
                            IsReadOnly = item.File.Document?.IsReadOnly ?? false,
                            Right = item.Info?.Right,
                            State = StateOf(item.File, item.Info),
                            IsOpen = item.File.Document != null,
                        }
                    );
                }
            }

            RestoreFileSelection();
            SyncFileTabs();
            Raise(nameof(IsStartShown));
            Raise(nameof(AllChipText));
            Raise(nameof(DxfChipText));
            Raise(nameof(HasOwnFiles));
            Raise(nameof(OwnChipText));
            Raise(nameof(OutOfDateChipText));
        }

        /// <summary>
        /// Files in the order of the DRAWINGS list, under the key of the group each is headed by: a key starting 0 a folder, 1
        /// a group an extension names, 2 the drawings never saved. The open drawings view goes by when the drawings were
        /// opened, a drawing never saved last; the full list by name. A file an extension describes is listed under the group
        /// it names, after the folders of plain DXF files.
        /// </summary>
        private IEnumerable<KeyValuePair<string, List<(KnownFile File, CadFileInfo Info)>>> Grouped(
            IEnumerable<(KnownFile File, CadFileInfo Info)> files
        )
        {
            bool openOnly = _settings.DrawingsShowOpenOnly;
            var matching = files.GroupBy(
                f =>
                    f.Info != null ? "1" + f.Info.Group
                    : openOnly && !f.File.Document.HasFile ? NotSavedKey
                    : "0" + (openOnly ? OpenFolderOf(f.File) : f.File.Folder),
                StringComparer.OrdinalIgnoreCase
            );
            var shown = openOnly
                ? matching
                    .OrderBy(g => g.Key == NotSavedKey ? 1 : 0)
                    .ThenBy(g => g.Min(f => f.File.OpenOrder))
                    .ThenBy(g => g.Key, StringComparer.Ordinal)
                : matching
                    .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(g => g.Key, StringComparer.Ordinal);

            return shown.Select(g => new KeyValuePair<string, List<(KnownFile File, CadFileInfo Info)>>(
                g.Key,
                (
                    openOnly
                        ? g.OrderBy(f => f.File.OpenOrder).ThenBy(f => f.File.Path, StringComparer.Ordinal)
                        : g.OrderBy(f => f.Info?.Label ?? f.File.Name, StringComparer.OrdinalIgnoreCase)
                            .ThenBy(f => f.Info?.Label ?? f.File.Name, StringComparer.Ordinal)
                            .ThenBy(f => f.File.Path, StringComparer.Ordinal)
                ).ToList()
            ));
        }

        /// <summary>Raises what the view of the DRAWINGS list shows after it changed: its rows, chips, button and tooltip.</summary>
        private void RaiseDrawingsView()
        {
            RebuildRows();
            Raise(nameof(DrawingsShowOpenOnly));
            Raise(nameof(DrawingsShowOpenOnlyToolTip));
        }

        /// <summary>The key of the group of drawings never saved, in the open drawings view; no other key starts with 2.</summary>
        private const string NotSavedKey = "2";

        /// <summary>The folder an open drawing is listed under: that of the file it is saved to, where it was saved last.</summary>
        private static string OpenFolderOf(KnownFile file) =>
            System.IO.Path.IsPathRooted(file.Document.FileName)
                ? System.IO.Path.GetDirectoryName(file.Document.FileName)
                : file.Folder;

        /// <summary>The files of the list now: <see cref="Listed"/>, or only the drawings open with <see cref="DrawingsShowOpenOnly"/>.</summary>
        private IEnumerable<KnownFile> Shown() => Shown(Listed());

        private IEnumerable<KnownFile> Shown(IEnumerable<KnownFile> files) =>
            _settings.DrawingsShowOpenOnly ? files.Where(f => f.Document != null) : files;

        /// <summary>
        /// The files the list shows: all but a file found in a folder that a document listed under another key is saved to,
        /// as a document an extension just made is saved; the document's row stands for it.
        /// </summary>
        private IEnumerable<KnownFile> Listed()
        {
            var saved = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (KnownFile file in _files.Values)
            {
                if (
                    file.Document != null
                    && !string.IsNullOrEmpty(file.Document.FileName)
                    && System.IO.Path.IsPathRooted(file.Document.FileName)
                )
                {
                    saved.Add(file.Document.FileName);
                }
            }

            return _files.Values.Where(f => f.Document != null || !saved.Contains(f.Path));
        }

        /// <summary>The view of one space and whether it is still fitted to the space's extents.</summary>
        private sealed class ViewState
        {
            public ViewState(CadView view)
            {
                View = view;
            }

            public CadView View { get; }

            public bool FitPending { get; set; } = true;

            /// <summary>The tile of model space a drawing was saved with, whose view the view is fitted to while it is still fitted: set for a drawing that opens tiled, null once the view is zoomed to its extents.</summary>
            public CadTiledViewport SavedTile { get; set; }

            /// <summary>Whether a paper-space layout view is still fitted by <see cref="CadZoom.FitLayoutInitialView"/> rather than explicit extents (cleared by <see cref="MainViewModel.ZoomExtents"/>).</summary>
            public bool InitialLayoutFit { get; set; }
        }

        /// <summary>A file of the list: open, with a document, its command line and the view of each space shown, or only found in a folder.</summary>
        private sealed class KnownFile
        {
            public KnownFile(string path, string folder)
            {
                Path = path;
                Folder = folder ?? string.Empty;
            }

            public string Path { get; set; }

            public string Folder { get; set; }

            public string Name
            {
                get
                {
                    string name = System.IO.Path.GetFileName(Path);
                    return string.IsNullOrEmpty(name) ? Path : name;
                }
            }

            public bool IsDxf => CadDrawingFile.IsDrawingName(Name) || Document != null;

            public CadDocument Document { get; set; }

            public CadCommandSession Session { get; set; }

            /// <summary>The watch for standards violations of the drawing; null until it was shown.</summary>
            public CadStandardsWatch Standards { get; set; }

            /// <summary>The handler attached to <see cref="CadTiledViewports.Changed"/> for this file; null until attached or after detached.</summary>
            public EventHandler TilesChangedHandler { get; set; }

            /// <summary>Where the drawing came in the order the drawings were opened, from 1; 0 while it is not open. A document read again from its file keeps it.</summary>
            public int OpenOrder { get; set; }

            /// <summary>Whether the drawing changed since autosave last wrote its copy or the drawing was saved: what autosave looks at before it writes the copy again.</summary>
            public bool AutosaveDue { get; set; } = true;

            /// <summary>Whether the last autosave copy of the drawing could not be written, so that the failure is said once and not at every try.</summary>
            public bool AutosaveFailed { get; set; }

            /// <summary>Stable 8-hex-character tag distinguishing an untitled drawing's autosave copy from another app's or drawing's; null until autosaved.</summary>
            public string AutosaveToken { get; set; }

            /// <summary>The drawing's SNAP, GRID, ORTHO, lineweights and spacings, shown while it is.</summary>
            public DraftingState Drafting { get; set; } = new DraftingState();

            /// <summary>How many lines of the session's history <see cref="MainViewModel.History"/> holds.</summary>
            public int Synced { get; set; }

            /// <summary>What was said with no drawing shown before this one was, shown above its lines.</summary>
            public string[] Earlier { get; set; } = Array.Empty<string>();

            public Dictionary<CadSpace, ViewState> Views { get; } = new Dictionary<CadSpace, ViewState>();

            /// <summary>What the first extension that knows the file's document says of it; null for a file none knows.</summary>
            public CadFileInfo Info(IReadOnlyList<CadWorkspaceExtension> extensions)
            {
                if (Document != null)
                {
                    foreach (CadWorkspaceExtension extension in extensions)
                    {
                        CadFileInfo info = extension.DescribeFile(Document);

                        if (info != null)
                        {
                            return info;
                        }
                    }
                }

                foreach (CadWorkspaceExtension extension in extensions)
                {
                    CadFileInfo info = extension.DescribeFile(Path);

                    if (info != null)
                    {
                        return info;
                    }
                }

                return null;
            }

            /// <summary>"DWG" for a .dwg file, "DXF" for any other.</summary>
            public string Kind => CadDrawingFile.IsDwgName(Name) ? "DWG" : "DXF";

            public ViewState ViewOf(CadSpace space, double width, double height)
            {
                if (!Views.TryGetValue(space, out ViewState state))
                {
                    if (space.ShownView != null)
                    {
                        state = new ViewState(space.ShownView) { FitPending = false };
                    }
                    else
                    {
                        var view = new CadView(width, height);
                        CadTiledViewport tile = CadZoom.FitInitialView(Document, space, view, headless: false);
                        state = new ViewState(view) { SavedTile = tile, InitialLayoutFit = !space.IsModel };
                    }

                    Views[space] = state;
                }

                return state;
            }

            /// <summary>Fits a view that is still fitted: to the view of the tile the drawing was saved with, to a layout's initial view, or to the extents of its space.</summary>
            public void Fit(CadSpace space, ViewState state)
            {
                CadTiledViewport tile = state.SavedTile;

                if (CadZoom.HasValidTile(tile))
                {
                    state.View.ZoomToHeight(tile.Center.X, tile.Center.Y, tile.Height);
                }
                else if (!space.IsModel && state.InitialLayoutFit)
                {
                    CadZoom.FitLayoutInitialView(space, state.View);
                }
                else
                {
                    state.View.ZoomTo(CadZoom.Extents(Document, space));
                }
            }

            public string Detail()
            {
                if (Document != null)
                {
                    int layouts = Document.Spaces.Count - 1;
                    return CadTexts.Plural(
                        "ui.main.entities-layouts",
                        layouts,
                        Kind,
                        Count(Document.EntityCount),
                        Count(layouts)
                    );
                }

                try
                {
                    var info = new FileInfo(Path);
                    return info.Exists
                        ? CadTexts.Format("ui.main.kb-2", Kind, Count((int)Math.Max(1, (info.Length + 1023) / 1024)))
                        : Kind;
                }
                catch (Exception ex)
                    when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException)
                {
                    return Kind;
                }
            }
        }
    }

    /// <summary>The dot of a file in the DRAWINGS list.</summary>
    public enum CadFileState
    {
        /// <summary>No dot: a DXF saved as it is.</summary>
        None,

        /// <summary>Blue: changed since it was saved, or edited by hand since it was made.</summary>
        Edited,

        /// <summary>Amber: made from something that has changed since.</summary>
        OutOfDate,

        /// <summary>Green: made from what it was made from, as that is now.</summary>
        UpToDate,
    }

    /// <summary>
    /// A new document an extension offers beside NEW (<see cref="CadWorkspaceExtension.NewDocumentOffer"/>): the words the
    /// start screen, the application menu and the command line say for it, and what running it does.
    /// </summary>
    /// <remarks>
    /// An extension that makes plans from surveys offers <c>new CadNewDocumentOffer("Plan from a survey", "New plan from a
    /// survey…  ·  Ctrl+N", "Make a plan from a survey (PLANNEW)", "Open and edit any 2D drawing, or make plans from
    /// surveys. No file is open.", "Welcome. Ctrl+O opens a DXF, Ctrl+N makes a plan from a survey.", () => ShowDialog())</c>.
    /// </remarks>
    public sealed class CadNewDocumentOffer
    {
        /// <summary>Makes an offer.</summary>
        /// <param name="name">The name of its entry in the New list of the application menu.</param>
        /// <param name="buttonText">The text of its button on the start screen, with the key.</param>
        /// <param name="description">The line under its entry in the application menu, and the tooltip of its button.</param>
        /// <param name="startScreenText">The line under the name of the app on the start screen.</param>
        /// <param name="welcomeText">The line the command line shows before anything has been written to it.</param>
        /// <param name="run">What running it does: shows the extension's dialog, for one.</param>
        /// <exception cref="ArgumentException">Thrown when a text is null or empty.</exception>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="run"/> is null.</exception>
        public CadNewDocumentOffer(
            string name,
            string buttonText,
            string description,
            string startScreenText,
            string welcomeText,
            Action run
        )
        {
            Name = Text(name, nameof(name));
            ButtonText = Text(buttonText, nameof(buttonText));
            Description = Text(description, nameof(description));
            StartScreenText = Text(startScreenText, nameof(startScreenText));
            WelcomeText = Text(welcomeText, nameof(welcomeText));
            _run = run ?? throw new ArgumentNullException(nameof(run));
        }

        private readonly Action _run;

        /// <summary>Gets the name of its entry in the New list of the application menu.</summary>
        public string Name { get; }

        /// <summary>Gets the text of its button on the start screen, with the key.</summary>
        public string ButtonText { get; }

        /// <summary>Gets the line under its entry in the application menu, and the tooltip of its button.</summary>
        public string Description { get; }

        /// <summary>Gets the line under the name of the app on the start screen.</summary>
        public string StartScreenText { get; }

        /// <summary>Gets the line the command line shows before anything has been written to it.</summary>
        public string WelcomeText { get; }

        /// <summary>Runs the offer: Ctrl+N, its button and its entry in the application menu do this.</summary>
        public void Run() => _run();

        private static string Text(string value, string name) =>
            string.IsNullOrEmpty(value) ? throw new ArgumentException("The text is empty.", name) : value;
    }

    /// <summary>
    /// How the DRAWINGS list, the title bar and the status bar show a document an extension knows: the group it is listed
    /// under, its label and line of detail, the text at its right, its dot, the title and the state texts.
    /// </summary>
    /// <remarks>
    /// A plan P-101 an extension made from a survey is <c>new CadFileInfo("Surveys", "P-101", "Level 2 · rev B", "A2",
    /// CadFileState.Edited, "P-101 · Level 2", "Source: survey 7 · connected", "1 plan out of date")</c>.
    /// </remarks>
    public sealed class CadFileInfo
    {
        /// <summary>Makes what the list says of a document.</summary>
        /// <param name="group">The header it is listed under.</param>
        /// <param name="label">Its name in the list.</param>
        /// <param name="detail">The line under the name; null for none.</param>
        /// <param name="right">The short text at the right of the row, as the sheet size; null for none.</param>
        /// <param name="state">Its dot.</param>
        /// <param name="title">The title bar's text for it; null for the document's title.</param>
        /// <param name="statusText">The status bar's state text; null for "Saved" or "Unsaved changes".</param>
        /// <param name="statusNote">A second state text, drawn as a warning; null for none.</param>
        public CadFileInfo(
            string group,
            string label,
            string detail,
            string right,
            CadFileState state,
            string title = null,
            string statusText = null,
            string statusNote = null
        )
        {
            Group = group ?? string.Empty;
            Label = label ?? string.Empty;
            Detail = detail;
            Right = right;
            State = state;
            Title = title;
            StatusText = statusText;
            StatusNote = statusNote;
        }

        /// <summary>Gets the header the document is listed under.</summary>
        public string Group { get; }

        /// <summary>Gets its name in the list.</summary>
        public string Label { get; }

        /// <summary>Gets the line under the name; null for none.</summary>
        public string Detail { get; }

        /// <summary>Gets the short text at the right of the row; null for none.</summary>
        public string Right { get; }

        /// <summary>Gets its dot.</summary>
        public CadFileState State { get; }

        /// <summary>Gets the title bar's text for it; null for the document's title.</summary>
        public string Title { get; }

        /// <summary>Gets the status bar's state text; null for the presenter's own.</summary>
        public string StatusText { get; }

        /// <summary>Gets a second state text, drawn as a warning; null for none.</summary>
        public string StatusNote { get; }
    }

    /// <summary>
    /// What a host adds to the presenter without the presenter knowing it (A16: a library that makes model drawings adds them this way): a ribbon
    /// tab after Home, shown while <see cref="IsTabVisible"/>; a panel of its own at the left of the window
    /// (<see cref="SidePanelContent"/>); commands on the command line of every document; a new
    /// document of its own beside NEW; words for its own documents in the DRAWINGS list, the title and the status bar; rows
    /// and a banner in Properties, the rows typed into, ticked or chosen where they are given a setter; items in the canvas's
    /// right-click menu for the objects selected; buttons in the header of the DRAWINGS list. It is added with <see cref="MainViewModel.AddExtension"/>; every member has a default that
    /// adds nothing.
    /// </summary>
    public abstract class CadWorkspaceExtension : ObservableObject
    {
        private bool _isTabVisible;
        private bool _isTabSelected;
        private object _tabContent;
        private object _sidePanelContent;
        private bool _isSidePanelVisible = true;

        /// <summary>Gets the name of the ribbon tab it adds, as "Surveys"; null for none.</summary>
        public virtual string TabHeader => null;

        /// <summary>Gets the name of the chip of the DRAWINGS list for its documents, as "Plans from surveys"; null for none.</summary>
        public virtual string FileKindName => null;

        /// <summary>
        /// Gets the new document it offers beside NEW: the start screen, the New entry of the application menu and Ctrl+N
        /// show and run it (see <see cref="MainViewModel.NewDocumentOffer"/>); null for none.
        /// </summary>
        public virtual CadNewDocumentOffer NewDocumentOffer => null;

        /// <summary>Gets the title of the panel it adds at the left of the window, as "Plans"; null for none.</summary>
        public virtual string SidePanelHeader => null;

        /// <summary>
        /// Gets or sets what its panel at the left of the window shows under <see cref="SidePanelHeader"/>: a WPF element, or a
        /// view model the window has a template for; null, as it is until set, for no panel. The window shows the panel of the
        /// first extension that has one, left of the DRAWINGS list, 320 pixels wide until the user drags its edge.
        /// </summary>
        public object SidePanelContent
        {
            get => _sidePanelContent;
            set => Set(ref _sidePanelContent, value);
        }

        /// <summary>
        /// Gets or sets whether its panel is shown now; true, as it is until set. A panel with no <see cref="SidePanelContent"/>
        /// is not shown whatever this says.
        /// </summary>
        public bool IsSidePanelVisible
        {
            get => _isSidePanelVisible;
            set => Set(ref _isSidePanelVisible, value);
        }

        /// <summary>Gets or sets what its ribbon tab shows: a WPF element, or a view model the window has a template for.</summary>
        public object TabContent
        {
            get => _tabContent;
            set => Set(ref _tabContent, value);
        }

        /// <summary>Gets whether its ribbon tab is shown now, as a tab of one kind of document only while one is open.</summary>
        public bool IsTabVisible
        {
            get => _isTabVisible;
            protected set => Set(ref _isTabVisible, value);
        }

        /// <summary>Gets whether its ribbon tab is the one shown; <see cref="MainViewModel.SelectedTab"/> sets it.</summary>
        public bool IsTabSelected
        {
            get => _isTabSelected;
            internal set => Set(ref _isTabSelected, value);
        }

        /// <summary>Adds its commands and their aliases to the command line of a document, as the document is opened.</summary>
        /// <param name="registry">The registry of the document's command line.</param>
        public virtual void AddCommands(CadCommandRegistry registry) { }

        /// <summary>Runs a command typed with no document open, as one that makes a document; false for one it does not know.</summary>
        /// <param name="typed">The name or alias typed.</param>
        /// <returns>Whether it ran it.</returns>
        public virtual bool TryRunWithoutDocument(string typed) => false;

        /// <summary>Says how the list shows a document of its own; null for one it does not know.</summary>
        /// <param name="document">The document.</param>
        /// <returns>What the list shows, or null.</returns>
        public virtual CadFileInfo DescribeFile(CadDocument document) => null;

        /// <summary>
        /// Says how the list shows a file of its own by its path, open or not, so that a file listed and not opened (as
        /// <see cref="MainViewModel.ShowFolder"/> lists them) has its own name too; null for one it does not know. The list asks
        /// <see cref="DescribeFile(CadDocument)"/> first for a file that is open. It is asked often: answer from memory.
        /// </summary>
        /// <param name="path">The full path of the file.</param>
        /// <returns>What the list shows, or null.</returns>
        public virtual CadFileInfo DescribeFile(string path) => null;

        /// <summary>
        /// Changes what Properties shows of the selection of a document of its own: the groups and the label, and the banner on
        /// top; the description as given, and no banner, for a document it does not know. A row it makes with a setter
        /// (<see cref="CadPropertyRow(string, string, Func{string, string}, IReadOnlyList{string})"/>,
        /// <see cref="CadPropertyRow.Check"/>) is edited in the palette as the presenter's own rows are, and a row with none is
        /// only read.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="handles">The handles selected, in ordinal order; empty for none.</param>
        /// <param name="shown">What Properties shows otherwise.</param>
        /// <param name="banner">The banner; null for none.</param>
        /// <returns>What Properties shows.</returns>
        public virtual CadSelectionInfo DescribeSelection(
            CadDocument document,
            IReadOnlyList<string> handles,
            CadSelectionInfo shown,
            out string banner
        )
        {
            banner = null;
            return shown;
        }

        /// <summary>
        /// Adds items to the canvas's right-click menu for the objects selected of a document of its own, as AutoCAD adds the menu
        /// of an object: they come first in the Edit menu, before the presenter's own items, and the presenter draws them in its own
        /// look. Asked each time the menu opens, with objects selected and no command running; not asked with nothing selected.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="handles">The handles selected, in ordinal order.</param>
        /// <returns>The items, in order; null or empty for none, as for a document it does not know.</returns>
        public virtual IReadOnlyList<CadExtensionMenuItem> CanvasMenuItems(
            CadDocument document,
            IReadOnlyList<string> handles
        ) => null;

        /// <summary>
        /// Gets the buttons it adds to the header of the DRAWINGS list, left of the presenter's own Refresh and Open buttons, in
        /// order; none by default.
        /// </summary>
        public virtual IReadOnlyList<CadExtensionButton> FileListButtons => Array.Empty<CadExtensionButton>();

        /// <summary>
        /// Tells the extension a DXF file has been opened (Open, or a row of the file list), before it is shown, so that it can
        /// take a document of its own back: a document it wrote, saved and opened again, registers its owner here.
        /// </summary>
        /// <param name="document">The document opened.</param>
        public virtual void DocumentOpened(CadDocument document) { }

        /// <summary>
        /// Tells the extension a document has been saved to its file (Save, Save As, QSAVE, Ctrl+S, Save All), as soon as the
        /// file is written, so that a host can stamp its own record of the file. The document is the one saved and
        /// <paramref name="path"/> the full path of its file, the new one after Save As. It is called before the list of
        /// files has taken a new name: do not save, close or reload a document in it.
        /// </summary>
        /// <param name="document">The document saved.</param>
        /// <param name="path">The full path of the file it was saved to.</param>
        public virtual void DocumentSaved(CadDocument document, string path) { }

        /// <summary>Tells the extension a document has been closed (CLOSE), so that it lets go of what it kept of it.</summary>
        /// <param name="document">The document closed.</param>
        public virtual void DocumentClosed(CadDocument document) { }
    }
}
