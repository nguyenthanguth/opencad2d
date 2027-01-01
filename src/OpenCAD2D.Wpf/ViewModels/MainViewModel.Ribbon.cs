using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Input;
using GeometryHelper;
using GeometryHelper.Dxf;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The Insert ribbon tab, as AutoCAD 2021's for what the presenter has built: Block (Insert, its gallery of the drawing's
    /// blocks, Edit Attribute), Block Definition (Create Block, Define Attributes, Manage Attributes, Block Editor), Reference
    /// (Attach, Clip, Adjust, Underlay Layers, the frames and the snap of underlays; its launcher opens External References),
    /// Import, Data and Linking and Extraction. A drawing with the blocks DOOR_900 and GRID_BUBBLE shows their two tiles in the
    /// gallery in that order, and a click on DOOR_900 starts INSERT placing it.
    /// </summary>
    public sealed class InsertRibbonViewModel : ObservableObject
    {
        private IReadOnlyList<BlockTileViewModel> _gallery = Array.Empty<BlockTileViewModel>();
        private BlockPictures _galleryPictures;
        private bool _isGalleryOpen;
        private bool _isHomeGalleryOpen;

        internal InsertRibbonViewModel(MainViewModel model)
        {
            Model = model;
            OpenGalleryCommand = new DelegateCommand(_ => IsGalleryOpen = true);
            OpenHomeGalleryCommand = new DelegateCommand(_ => IsHomeGalleryOpen = true);
            InsertBlockCommand = new DelegateCommand(p =>
            {
                IsGalleryOpen = false;
                IsHomeGalleryOpen = false;
                model.InsertBlock(p as string);
            });
            OpenPaletteCommand = new DelegateCommand(p =>
            {
                IsGalleryOpen = false;
                IsHomeGalleryOpen = false;
                model.OpenBlocksPalette(p as string);
            });
            var externalReferences = new DelegateCommand(_ => model.ToggleExternalReferences(), _ => model.HasDocument);
            model.PropertyChanged += (s, e) =>
            {
                if (e.PropertyName == nameof(MainViewModel.HasDocument))
                {
                    externalReferences.RaiseCanExecuteChanged();
                }
                else if (e.PropertyName == nameof(MainViewModel.Document))
                {
                    IsGalleryOpen = false;
                    IsHomeGalleryOpen = false;
                    ClearGallery();
                }
                else if (e.PropertyName == nameof(MainViewModel.SelectedTab))
                {
                    IsGalleryOpen = false;
                    IsHomeGalleryOpen = false;
                }
            };
            ExternalReferencesLauncherCommand = externalReferences;
        }

        /// <summary>Gets the window's view model, whose commands the buttons run.</summary>
        public MainViewModel Model { get; }

        /// <summary>Gets the command of the launcher of Reference: EXTERNALREFERENCES where the External References palette is hidden, the palette closed where it is shown.</summary>
        public ICommand ExternalReferencesLauncherCommand { get; }

        /// <summary>Gets the command of Insert › Block › Insert ▾, which drops the Insert tab's gallery.</summary>
        public ICommand OpenGalleryCommand { get; }

        /// <summary>Gets the command of Home › Block › Insert ▾, which drops the Home tab's gallery.</summary>
        public ICommand OpenHomeGalleryCommand { get; }

        /// <summary>Gets the command a tile of the gallery runs, given the block's name: INSERT started, placing that block with the palette's options.</summary>
        public ICommand InsertBlockCommand { get; }

        /// <summary>
        /// Gets the command of the gallery's lines under the tiles, given the palette's tab: INSERT started, the Blocks palette
        /// opened on that tab, "Recent" or "Other drawing".
        /// </summary>
        public ICommand OpenPaletteCommand { get; }

        /// <summary>Gets or sets whether the Insert tab's gallery is dropped below Insert ▾; dropped, its tiles are read from the drawing shown.</summary>
        public bool IsGalleryOpen
        {
            get => _isGalleryOpen;
            set
            {
                if (Set(ref _isGalleryOpen, value))
                {
                    if (value)
                    {
                        IsHomeGalleryOpen = false;
                        Refill();
                    }
                    else
                    {
                        _galleryPictures?.Stop();
                    }
                }
            }
        }

        /// <summary>Gets or sets whether the Home tab's gallery is dropped below Insert ▾; dropped, its tiles are read from the drawing shown.</summary>
        public bool IsHomeGalleryOpen
        {
            get => _isHomeGalleryOpen;
            set
            {
                if (Set(ref _isHomeGalleryOpen, value))
                {
                    if (value)
                    {
                        IsGalleryOpen = false;
                        Refill();
                    }
                    else
                    {
                        _galleryPictures?.Stop();
                    }
                }
            }
        }

        /// <summary>Gets the tiles of the gallery, the drawing's blocks in the order of the Blocks palette: by name, letters of either case alike.</summary>
        public IReadOnlyList<BlockTileViewModel> Gallery => _gallery;

        /// <summary>Gets whether the drawing has a block to show; with none the gallery reads "No blocks in this drawing".</summary>
        public bool HasGallery => _gallery.Count > 0;

        /// <summary>Gets the line above the tiles: "Current drawing · plan-level2.dxf".</summary>
        public string GalleryTitle =>
            CadTexts.Format("ui.main.title.current-drawing", (Model.Document?.Title ?? string.Empty));

        /// <summary>Drops the cached gallery tiles so a closed or switched drawing's database is not retained.</summary>
        private void ClearGallery()
        {
            _galleryPictures?.Stop();
            _gallery = Array.Empty<BlockTileViewModel>();
            Raise(nameof(Gallery));
            Raise(nameof(HasGallery));
            Raise(nameof(GalleryTitle));
        }

        /// <summary>The tiles read again from the drawing shown, their pictures drawn when first shown.</summary>
        private void Refill()
        {
            CadDocument document = Model.Document;
            _galleryPictures?.Stop();

            if (document == null)
            {
                _gallery = Array.Empty<BlockTileViewModel>();
            }
            else
            {
                BlockPictures pictures = _galleryPictures = new BlockPictures(
                    document.Database,
                    document.Fonts,
                    72,
                    48
                );
                _gallery = CadBlocks
                    .Named(document.Database)
                    .Select(b => new BlockTileViewModel(b.Name, b.Comments, pictures.Draw, pictures))
                    .ToList();
            }

            Raise(nameof(Gallery));
            Raise(nameof(HasGallery));
            Raise(nameof(GalleryTitle));
        }
    }

    /// <summary>
    /// The Annotate ribbon tab, as AutoCAD 2021's: Text, Dimensions, Centerlines, Leaders, Tables, Markup and Annotation Scaling,
    /// each button starting its command through <see cref="MainViewModel.StartCommandCommand"/> or
    /// <see cref="MainViewModel.StartCommandWithOptionCommand"/>, as the buttons of Home do. The launchers of Text, Dimensions,
    /// Leaders and Tables start STYLE, DIMSTYLE, MLEADERSTYLE and TABLESTYLE.
    /// </summary>
    public sealed class AnnotateRibbonViewModel
    {
        internal AnnotateRibbonViewModel(MainViewModel model)
        {
            Model = model;
            TextLauncherCommand = Launcher(model, "STYLE");
            DimensionsLauncherCommand = Launcher(model, "DIMSTYLE");
            LeadersLauncherCommand = Launcher(model, "MLEADERSTYLE");
            TablesLauncherCommand = Launcher(model, "TABLESTYLE");
        }

        /// <summary>Gets the window's view model, whose commands the buttons run.</summary>
        public MainViewModel Model { get; }

        /// <summary>Gets the command of the launcher of Text: STYLE, the Text Style dialog.</summary>
        public ICommand TextLauncherCommand { get; }

        /// <summary>Gets the command of the launcher of Dimensions: DIMSTYLE, the Dimension Style Manager.</summary>
        public ICommand DimensionsLauncherCommand { get; }

        /// <summary>Gets the command of the launcher of Leaders: MLEADERSTYLE, the Multileader Style Manager.</summary>
        public ICommand LeadersLauncherCommand { get; }

        /// <summary>Gets the command of the launcher of Tables: TABLESTYLE, the Table Style dialog.</summary>
        public ICommand TablesLauncherCommand { get; }

        /// <summary>The command of a panel's launcher: <paramref name="command"/> started as its button starts it, while a drawing is shown.</summary>
        internal static ICommand Launcher(MainViewModel model, string command)
        {
            var launcher = new DelegateCommand(_ => model.StartButtonCommand(command), _ => model.HasDocument);
            model.PropertyChanged += (s, e) =>
            {
                if (e.PropertyName == nameof(MainViewModel.HasDocument))
                {
                    launcher.RaiseCanExecuteChanged();
                }
            };
            return launcher;
        }
    }

    /// <summary>
    /// The View ribbon tab: Navigate (Zoom Extents, Window, Previous, In, Out, Pan, Regen), Views (Model, Layout), Interface
    /// (the DRAWINGS list and Properties shown or hidden) and the drafting toggles GRID, SNAP, ORTHO, POLAR and OSNAP, the
    /// very toggles of the status bar.
    /// </summary>
    public sealed class ViewRibbonViewModel : ObservableObject
    {
        private readonly MainViewModel _model;

        internal ViewRibbonViewModel(MainViewModel model)
        {
            _model = model;
            RunCommand = new DelegateCommand(p => model.RunCommandLine(p as string));
            var modelSpace = new DelegateCommand(
                _ => model.SelectSpace(model.Document?.ModelSpace),
                _ => model.CanAddLayout
            );
            var layout = new DelegateCommand(
                _ => model.SelectSpace(model.Document?.Spaces.FirstOrDefault(s => !s.IsModel)),
                _ => model.CanAddLayout
            );
            ModelSpaceCommand = modelSpace;
            LayoutCommand = layout;
            model.PropertyChanged += (s, e) =>
            {
                if (
                    e.PropertyName == nameof(MainViewModel.HasDocument)
                    || e.PropertyName == nameof(MainViewModel.IsModelSpace)
                    || e.PropertyName == nameof(MainViewModel.IsBlockEditing)
                    || e.PropertyName == nameof(MainViewModel.CanAddLayout)
                )
                {
                    Raise(nameof(CanUseModelViewports));
                    modelSpace.RaiseCanExecuteChanged();
                    layout.RaiseCanExecuteChanged();
                }
            };
        }

        /// <summary>Gets the window's view model.</summary>
        public MainViewModel Model => _model;

        /// <summary>Gets whether the Model Viewports controls can be used: in model space, outside the Block Editor.</summary>
        public bool CanUseModelViewports => _model.CanUseModelViewports;

        /// <summary>Gets the command that runs a line of the command line, given it, as "ZOOM 2X": ZOOM and PAN run transparently while another command waits, and other commands (as REGEN) end any running.</summary>
        public ICommand RunCommand { get; }

        /// <summary>Gets the command that shows model space.</summary>
        public ICommand ModelSpaceCommand { get; }

        /// <summary>Gets the command that shows the first layout of the drawing.</summary>
        public ICommand LayoutCommand { get; }

        /// <summary>Gets the toggle GRID of the status bar.</summary>
        public StatusToggleViewModel Grid => Toggle("GRID");

        /// <summary>Gets the toggle SNAP of the status bar.</summary>
        public StatusToggleViewModel Snap => Toggle("SNAP");

        /// <summary>Gets the toggle ORTHO of the status bar.</summary>
        public StatusToggleViewModel Ortho => Toggle("ORTHO");

        /// <summary>Gets the toggle POLAR of the status bar.</summary>
        public StatusToggleViewModel Polar => Toggle("POLAR");

        /// <summary>Gets the toggle OSNAP of the status bar.</summary>
        public StatusToggleViewModel Osnap => Toggle("OSNAP");

        private StatusToggleViewModel Toggle(string name) => _model.Toggles.First(t => t.Name == name);
    }

    /// <summary>
    /// The ribbon tabs Insert, Annotate and View, a new drawing (QNEW), Save As (SAVEAS), a new layout, the panels shown or
    /// hidden and the drafting toggles as typed commands (GRID, SNAP, ORTHO, POLAR, OSNAP).
    /// </summary>
    public sealed partial class MainViewModel
    {
        private CadBuiltInTab _insertTab;
        private CadBuiltInTab _annotateTab;
        private CadBuiltInTab _viewTab;
        private DelegateCommand _newCommand;
        private DelegateCommand _newFromTemplateCommand;
        private DelegateCommand _saveAsCommand;
        private DelegateCommand _newLayoutCommand;
        private bool _fileListShown;
        private bool _propertiesShown = true;
        private bool _ribbonShown = true;
        private bool _canPasteToOriginalCoordinates = true;
        private int _newDrawings;
        private DelegateCommand _startCommandWithOptionCommand;
        private DelegateCommand _startRepeatedCommand;
        private DelegateCommand _propertiesLauncherCommand;

        // The options a split button's choice gives the prompts that offer them, in order, as F for DRAWORDER's Front; empty for none.
        // A backslash among them leaves one prompt to the user (the start point of an arc), a semicolon answers one with Enter.
        private readonly List<string> _pendingOptions = new List<string>();
        private CadPrompt _pendingGate;

        // What a command of the window leaves to be done once it has ended: a document cannot be changed under a command running.
        private Action _afterCommand;

        /// <summary>Gets the Insert ribbon tab, always shown, after the extensions' tabs and before Annotate.</summary>
        public CadWorkspaceExtension InsertTab
        {
            get
            {
                if (_insertTab == null)
                {
                    _insertTab = new CadBuiltInTab(CadTexts.Get("ui.main.insert"), new InsertRibbonViewModel(this));
                    _builtInTabs.Add(_insertTab);
                }

                return _insertTab;
            }
        }

        /// <summary>Gets the Annotate ribbon tab, always shown, after Insert.</summary>
        public CadWorkspaceExtension AnnotateTab
        {
            get
            {
                if (_annotateTab == null)
                {
                    _annotateTab = new CadBuiltInTab(
                        CadTexts.Get("ui.main.annotate"),
                        new AnnotateRibbonViewModel(this)
                    );
                    _builtInTabs.Add(_annotateTab);
                }

                return _annotateTab;
            }
        }

        /// <summary>Gets the View ribbon tab, always shown, after Annotate.</summary>
        public CadWorkspaceExtension ViewTab
        {
            get
            {
                if (_viewTab == null)
                {
                    _viewTab = new CadBuiltInTab(CadTexts.Get("ui.main.view"), new ViewRibbonViewModel(this));
                    _builtInTabs.Add(_viewTab);
                }

                return _viewTab;
            }
        }

        /// <summary>Gets the command that makes a new drawing from the default template of Global settings, as QNEW (the quick access New, Ctrl+N and the start screen's New or Blank drawing).</summary>
        public ICommand NewCommand => _newCommand ?? (_newCommand = new DelegateCommand(_ => NewDrawing()));

        /// <summary>
        /// Gets the command that starts a new drawing from a template (the start screen's New from template and Ctrl+Shift+N):
        /// NEW with Select Template opened in the template folder, the DrawingTemplates folder beside the program where Global
        /// settings name none, shown even where it holds one template or none. Ctrl+N and <see cref="NewCommand"/> stay QNEW,
        /// which asks for no template.
        /// </summary>
        public ICommand NewFromTemplateCommand =>
            _newFromTemplateCommand
            ?? (_newFromTemplateCommand = new DelegateCommand(_ => NewDrawingChoosingTemplate()));

        /// <summary>Gets the command that runs SAVEAS (the quick access Save As).</summary>
        public ICommand SaveAsCommand =>
            _saveAsCommand ?? (_saveAsCommand = new DelegateCommand(_ => StartCommand("SAVEAS")));

        /// <summary>Gets the command of the + after the layout tabs: LAYOUT New, the layout named as offered (Layout2 after Layout1).</summary>
        public ICommand NewLayoutCommand =>
            _newLayoutCommand ?? (_newLayoutCommand = new DelegateCommand(_ => NewLayout()));

        /// <summary>
        /// Gets the command a split button's choice runs, given the command and its option, as "DRAWORDER F": the command is
        /// started, ending any running, and the option given to the first prompt that offers it, the objects asked before it
        /// picked by the user, as AutoCAD's ribbon macro <c>_draworder;\_f</c> does. "TEXTTOFRONT T" brings the text to the
        /// front at once; "DRAWORDER B" asks for the objects, then sends them to the back.
        /// </summary>
        public ICommand StartCommandWithOptionCommand =>
            _startCommandWithOptionCommand
            ?? (
                _startCommandWithOptionCommand = new DelegateCommand(
                    p => StartCommandWithOption(p as string),
                    _ => HasDocument
                )
            );

        /// <summary>
        /// Gets the command that starts the command named and starts it again each time it ends, until Esc, as the macros of
        /// AutoCAD's buttons that begin with an asterisk do (<c>*^C^C_point</c> of Multiple Points): MULTIPLE answered with the
        /// name. Three points typed after "POINT" make three points, and the fourth prompt waits for Esc.
        /// </summary>
        public ICommand StartRepeatedCommand =>
            _startRepeatedCommand
            ?? (_startRepeatedCommand = new DelegateCommand(p => StartRepeated(p as string), _ => HasDocument));

        /// <summary>
        /// Gets the command of the launcher of Home › Properties, as AutoCAD's macro: PROPERTIES where the palette is hidden,
        /// PROPERTIESCLOSE where it is shown.
        /// </summary>
        public ICommand PropertiesLauncherCommand =>
            _propertiesLauncherCommand
            ?? (
                _propertiesLauncherCommand = new DelegateCommand(
                    _ => StartCommand(IsPropertiesPanelShown ? "PROPERTIESCLOSE" : "PROPERTIES"),
                    _ => HasDocument
                )
            );

        /// <summary>
        /// Gets or sets whether a pick takes a selectable group whole (PICKSTYLE 1), as Home › Groups › Group Selection On/Off
        /// shows it; setting it switches PICKSTYLE as Ctrl+Shift+A does, writing "&lt;Group on&gt;" or "&lt;Group off&gt;".
        /// </summary>
        public bool IsGroupSelectionOn
        {
            get => _current != null && (_current.Document.PickStyle & 1) != 0;
            set
            {
                if (_current != null && value != IsGroupSelectionOn)
                {
                    _current.Session.TogglePickStyle();
                    SyncHistory();
                    Raise(nameof(IsGroupSelectionOn));
                }
            }
        }

        /// <summary>
        /// Gets or sets whether a pick adds to the selection (PICKADD not 0), as the Toggle value of PICKADD button of Properties
        /// shows it; setting it writes PICKADD 2 or 0, as the button does, with nothing said.
        /// </summary>
        public bool IsPickAddOn
        {
            get => _current != null && _current.Document.PickAdd != 0;
            set
            {
                if (_current != null && value != IsPickAddOn)
                {
                    _current.Document.PickAdd = value ? 2 : 0;
                    Raise(nameof(IsPickAddOn));
                }
            }
        }

        /// <summary>
        /// SELECT, as the Select Objects button of Properties starts it: asks "Select objects:" and makes the objects picked the
        /// selection, whatever was selected before. It changes nothing in the drawing, so it is no undo step.
        /// </summary>
        private static IEnumerable<CadPrompt> SelectCommandBody(CadCommandContext c)
        {
            yield return CadPrompt.ForSelection();

            if (c.Input.Kind == CadInputKind.Selection && c.Input.Handles.Count > 0)
            {
                c.Document.Selection.Set(c.Input.Handles);
            }
        }

        /// <summary>
        /// Gets or sets whether the DRAWINGS list is shown at the left (View › Interface); closed until asked for. Closed, no
        /// folder is listed for it and <see cref="FileRows"/> is empty; shown, the folders are listed and the rows made at once.
        /// </summary>
        public bool IsFileListShown
        {
            get => _fileListShown;
            set
            {
                if (value == _fileListShown)
                {
                    return;
                }

                // Before the change is raised: whoever hears it finds the rows as they are to be.
                _fileListShown = value;
                FillOrEmptyFileList();
                Raise(nameof(IsFileListShown));
            }
        }

        /// <summary>Gets or sets whether Properties is shown at the right (View › Interface; PROPERTIES shows it, PROPERTIESCLOSE hides it).</summary>
        public bool IsPropertiesPanelShown
        {
            get => _propertiesShown;
            set => Set(ref _propertiesShown, value);
        }

        /// <summary>
        /// Gets or sets whether the ribbon, its tabs and its panels, is shown above the canvas: Ctrl+3 shows or hides it, and
        /// RIBBON shows it where RIBBONCLOSE hides it, as AutoCAD's do. Hidden, the canvas takes its room.
        /// </summary>
        public bool IsRibbonShown
        {
            get => _ribbonShown;
            set => Set(ref _ribbonShown, value);
        }

        /// <summary>
        /// Gets whether Paste to Original Coordinates (PASTEORIG) in Home › Clipboard › Paste is enabled: false when the
        /// clipboard holds objects copied from the drawing shown, refreshed when the Paste menu opens.
        /// </summary>
        public bool CanPasteToOriginalCoordinates
        {
            get => _canPasteToOriginalCoordinates;
            private set => Set(ref _canPasteToOriginalCoordinates, value);
        }

        /// <summary>
        /// Probes the clipboard's drawing-source header once and returns whether Paste to Original Coordinates (PASTEORIG)
        /// is allowed for the drawing shown: false when no drawing is open or the clipboard holds objects copied from this
        /// drawing. Never reads the DXF body, plain text or a bitmap picture on built-in clipboards.
        /// </summary>
        private bool IsPasteToOriginalCoordinatesAllowed()
        {
            if (_current == null)
            {
                return false;
            }

            try
            {
                return !CadCommands.CameFrom(_clipboard, _current.Document);
            }
            catch (Exception exception) when (!(exception is OutOfMemoryException))
            {
                GeometryHelperLog.Warn("MainViewModel: the clipboard could not be read for Paste.", exception);
                return true;
            }
        }

        /// <summary>
        /// Reads the session clipboard once when Home › Clipboard › Paste opens and updates
        /// <see cref="CanPasteToOriginalCoordinates"/>: false when the clipboard holds objects copied from the drawing shown.
        /// </summary>
        internal void RefreshPasteMenu() => CanPasteToOriginalCoordinates = IsPasteToOriginalCoordinatesAllowed();

        /// <summary>
        /// Makes a new drawing and shows it, as AutoCAD's QNEW: of the default template of Global settings (Default Template
        /// File Name for QNEW) where one is set and found (<see cref="NewDrawingFrom"/>), else of the presenter's metric
        /// template (<see cref="CadTemplate"/>, the settings of acadiso.dwt: millimetres, ISO-25) with the layer 0 only, the
        /// current layer 0, and Layout1
        /// (<see cref="NewDrawingWithNoTemplate"/>), named Drawing1.dwg, then Drawing2.dwg, as AutoCAD's DWGNAME of a new
        /// drawing, so that Save As offers a DWG first; listed under Open drawings until it is saved to a file of its own.
        /// </summary>
        /// <returns>The document.</returns>
        public CadDocument NewDrawing()
        {
            string template = FindQnewTemplate(out string missing);
            CadDocument made = (template == null ? null : NewDrawingFrom(template)) ?? NewDrawingWithNoTemplate(true);

            // Said once the drawing is shown, on whose command line it belongs.
            if (missing != null)
            {
                Say(missing);
            }

            return made;
        }

        /// <summary>
        /// Runs a line of the command line from a button, as "ZOOM 2X" or "PAN": ZOOM and PAN run transparently while a command
        /// waits (as AutoCAD's navigation buttons do, with ZOOM E as <see cref="ZoomExtentsFromButton"/>), and other commands
        /// (as REGEN) end any running and answer their prompts with the words that follow.
        /// </summary>
        internal void RunCommandLine(string line)
        {
            string[] words = (line ?? string.Empty).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);

            if (_current == null || words.Length == 0)
            {
                return;
            }

            if (
                words.Length == 2
                && string.Equals(words[0], "ZOOM", StringComparison.OrdinalIgnoreCase)
                && string.Equals(words[1], "E", StringComparison.OrdinalIgnoreCase)
            )
            {
                ZoomExtentsFromButton();
                return;
            }

            if (words.Length == 1 && string.Equals(words[0], "PAN", StringComparison.OrdinalIgnoreCase))
            {
                StartButtonCommand("PAN");
                return;
            }

            if (string.Equals(words[0], "ZOOM", StringComparison.OrdinalIgnoreCase))
            {
                if (RefusedWhileOpening(line))
                {
                    return;
                }

                CadCommandSession session = _current.Session;

                if (session.IsRunning && string.Equals(session.Current?.Name, "ZOOM", StringComparison.Ordinal))
                {
                    AttachTiles(_current);

                    for (int i = 1; i < words.Length && session.IsRunning; i++)
                    {
                        session.FeedTyped(words[i]);
                    }

                    SyncHistory();
                    RunAfterCommand();
                    return;
                }

                if (session.CanRunTransparent)
                {
                    NoteCommandUsed("ZOOM");
                    RunTransparently("ZOOM", words.Skip(1).ToArray());
                    return;
                }
            }

            using (words.Length > 1 ? _current?.Session.FeedingMore() : null)
            {
                StartCommand(words[0]);
            }

            for (int i = 1; i < words.Length && IsCommandRunning; i++)
            {
                Execute(words[i]);
            }
        }

        /// <summary>Starts a command and has it start again each time it ends until Esc, as MULTIPLE does; ending any command running first.</summary>
        /// <param name="name">The name: POINT.</param>
        internal void StartRepeated(string name)
        {
            string trimmed = name?.Trim();

            if (_current == null || string.IsNullOrEmpty(trimmed) || RefusedWhileOpening(trimmed))
            {
                return;
            }

            AttachTiles(_current);
            NoteCommandUsed(trimmed);
            _current.Session.Start("MULTIPLE");
            _current.Session.Feed(trimmed);
            SyncHistory();
            RunAfterCommand();
        }

        /// <summary>
        /// Starts the command of a line as "DRAWORDER F", keeping its option for the first prompt that offers it. A line as
        /// "ARC \ C A" keeps several, each for the first prompt that offers it once the one before is answered: a backslash
        /// leaves the prompt it stands at to the user, a semicolon answers a prompt with Enter, and TAN is typed at a point prompt
        /// that takes the tangent override (CIRCLE 3P TAN \ TAN \ TAN), as AutoCAD's ribbon macros do.
        /// </summary>
        internal void StartCommandWithOption(string line)
        {
            string[] words = (line ?? string.Empty).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);

            if (_current == null || words.Length == 0)
            {
                return;
            }

            if (
                _current.Document.RefEdit != null
                && _current.Document.RefEdit.IsArraySource
                && string.Equals(words[0], "REFCLOSE", StringComparison.OrdinalIgnoreCase)
                && words.Length >= 2
            )
            {
                bool discard = words[1].StartsWith("D", StringComparison.OrdinalIgnoreCase);
                words = new[] { "-ARRAYCLOSE", discard ? "No" : "Yes" };
            }

            if (_current.Session.IsRunning)
            {
                _current.Session.EndCommands(CadEndReason.Cancel);
            }

            _pendingOptions.Clear();
            _pendingOptions.AddRange(words.Skip(1));
            _pendingGate = null;
            StartCommand(words[0]);
        }

        /// <summary>
        /// Gives the options kept by <see cref="StartCommandWithOption"/> to the prompts now asked where they offer them, one
        /// after the other; forgets them once the command has ended.
        /// </summary>
        private void AnswerPendingOption()
        {
            if (_pendingOptions.Count == 0)
            {
                return;
            }

            CadCommandSession session = _current?.Session;

            if (session == null || !session.IsRunning || session.Prompt == null)
            {
                _pendingOptions.Clear();
                _pendingGate = null;
                return;
            }

            string option = _pendingOptions[0];

            if (option == "\\")
            {
                if (_pendingGate == null)
                {
                    _pendingGate = session.Prompt;
                }
                else if (!ReferenceEquals(_pendingGate, session.Prompt))
                {
                    _pendingGate = null;
                    _pendingOptions.RemoveAt(0);
                    AnswerPendingOption();
                }
            }
            else if (option == ";")
            {
                _pendingOptions.RemoveAt(0);
                session.Feed(string.Empty);
            }
            else if (session.Prompt.MatchKeyword(option) != null)
            {
                _pendingOptions.RemoveAt(0);
                session.Feed(option);
            }
            else if (
                string.Equals(option, "TAN", StringComparison.OrdinalIgnoreCase)
                && session.Prompt.Kind == CadPromptKind.Point
                && session.Prompt.AcceptsText
            )
            {
                // The Tangent override typed at a point that takes it, as the macro of Tan, Tan, Tan types _tan before each point.
                _pendingOptions.RemoveAt(0);
                session.Feed(option);
            }
            else if (
                session.Prompt.Kind == CadPromptKind.Integer
                && int.TryParse(option, NumberStyles.Integer, CultureInfo.InvariantCulture, out _)
            )
            {
                // A whole number typed at the prompt for one, as the macro of Display and Plot Frames types 1 at IMAGEFRAME's.
                _pendingOptions.RemoveAt(0);
                session.Feed(option);
            }
        }

        /// <summary>The + of the layout tabs: LAYOUT New, Enter taking the name offered.</summary>
        private void NewLayout()
        {
            if (_current == null)
            {
                return;
            }

            StartCommand("LAYOUT");

            if (IsCommandRunning)
            {
                Execute("N");
            }

            if (IsCommandRunning)
            {
                Enter();
            }
        }

        /// <summary>
        /// The commands of the window this file adds: NEW and QNEW (see <c>MainViewModel.Templates.cs</c>), PROPERTIESCLOSE, RIBBON, RIBBONCLOSE, INPUTSEARCHOPTIONS and -INPUTSEARCHOPTIONS
        /// (the command line's Input Search Options), the toggles of the status bar typed (ORTHO, POLAR, DYN, GRID and SNAP),
        /// DSETTINGS with AutoCAD's alias DS, and OSNAP with its alias OS, which open Drafting Settings and leave the toggling
        /// of the object snaps to F3 and the status bar.
        /// </summary>
        private void AddWindowCommands(CadCommandRegistry registry)
        {
            registry.Add(new CadCommand("NEW", NewBody));
            registry.Add(new CadCommand("QNEW", QnewBody));
            registry.Add(new CadCommand("PROPERTIESCLOSE", PropertiesCloseBody));
            registry.Add(new CadCommand("RIBBON", RibbonBody));
            registry.Add(new CadCommand("RIBBONCLOSE", RibbonCloseBody));
            registry.Add(new CadCommand("INPUTSEARCHOPTIONS", InputSearchOptionsBody));
            registry.Add(new CadCommand("-INPUTSEARCHOPTIONS", InputSearchOptionsTyped));

            registry.Add(new CadCommand("GRID", GridBody));
            registry.Add(new CadCommand("SNAP", SnapBody));

            foreach (string name in new[] { "ORTHO", "POLAR", "DYN" })
            {
                registry.Add(new CadCommand(name, c => ToggleBody(c, name)));
            }

            registry.Add(new CadCommand("OSNAP", OsnapBody));
            registry.Add(new CadCommand("ISOPLANE", IsoplaneBody));
            registry.Add(new CadCommand("DSETTINGS", DraftingSettingsBody));
            AddBatchFourBWindowCommands(registry);
            AddMisc2WindowCommands(registry);
            AddPgpR32WindowCommands(registry);
            AddManageWindowCommands(registry);
            AddWorkspaceCommands(registry);
            var aliases = new Dictionary<string, string> { ["DS"] = "DSETTINGS", ["OS"] = "OSNAP" };
            registry.Shortcuts = new CadShortcuts(registry.Shortcuts.Aliases.Concat(aliases), registry.Shortcuts.Keys);
        }

        /// <summary>Does what a command of the window left to be done once it ended.</summary>
        private void RunAfterCommand()
        {
            Action after = _afterCommand;
            _afterCommand = null;
            after?.Invoke();
        }

        /// <summary>
        /// What a command of a script left to be done is done before the next line is read, as AutoCAD 2021's SCRIPT goes on in
        /// the drawing that OPEN, NEW or CLOSE shows: gives the session of the drawing then shown, null where none is left. A
        /// drawing the script opens is read before its next line, not in the background.
        /// </summary>
        private CadCommandSession ShownAfterScriptStep(CadCommandSession session)
        {
            if (_afterCommand == null)
            {
                return session;
            }

            SyncHistory();
            bool inBackground = OpensInBackground;
            OpensInBackground = false;

            try
            {
                RunAfterCommand();
            }
            finally
            {
                OpensInBackground = inBackground;
            }

            return _current?.Session;
        }

        /// <summary>Shows the tabs of the spaces again where the document's spaces changed, as LAYOUT New or its undo changes them.</summary>
        private void SyncSpaceTabs()
        {
            if (_current == null || SpaceTabs.Select(t => t.Space).SequenceEqual(TabSpaces(_current.Document)))
            {
                return;
            }

            SpaceTabs.Clear();

            foreach (CadSpace space in TabSpaces(_current.Document))
            {
                SpaceTabs.Add(
                    new SpaceTabViewModel(space, this) { IsActive = space == _current.Document.CurrentSpace }
                );
            }

            RaiseSpace();
            RebuildRows();
        }

        /// <summary>PROPERTIESCLOSE: Properties hidden.</summary>
        private IEnumerable<CadPrompt> PropertiesCloseBody(CadCommandContext c)
        {
            IsPropertiesPanelShown = false;
            return Array.Empty<CadPrompt>();
        }

        /// <summary>RIBBON: the ribbon shown.</summary>
        private IEnumerable<CadPrompt> RibbonBody(CadCommandContext c)
        {
            IsRibbonShown = true;
            return Array.Empty<CadPrompt>();
        }

        /// <summary>RIBBONCLOSE: the ribbon hidden.</summary>
        private IEnumerable<CadPrompt> RibbonCloseBody(CadCommandContext c)
        {
            IsRibbonShown = false;
            return Array.Empty<CadPrompt>();
        }

        /// <summary>
        /// ORTHO, POLAR, DYN typed: "Enter mode [ON/OFF] &lt;OFF&gt;:", the same toggle as the status bar's. OSNAP opens
        /// Drafting Settings (<see cref="OsnapBody"/>), as AutoCAD 2021's does; SNAP and GRID have their own (<see cref="SnapBody"/>, <see cref="GridBody"/>).
        /// </summary>
        private IEnumerable<CadPrompt> ToggleBody(CadCommandContext c, string name)
        {
            StatusToggleViewModel toggle = FindToggle(name);
            yield return CadPrompt.ForKeyword(
                CadTexts.Get("ui.main.enter-mode"),
                new[] { "ON", "OFF" },
                toggle.IsOn ? "ON" : "OFF"
            );

            if (c.Input.Is("ON") || c.Input.Is("OFF"))
            {
                SetToggle(toggle, c.Input.Is("ON"));

                // ORTHO on turns POLAR off, as AutoCAD's ORTHO does (AUTOSNAP 63 to 55).
                TurnOffOtherOfOrthoAndPolar(toggle);
            }
        }

        /// <summary>
        /// ISOPLANE: "Current isoplane: Left", then "Enter isometric plane setting [Left/Top/Right] &lt;Top&gt;:", Enter taking
        /// the next plane, and the plane taken written, as AutoCAD 2021 does whether the snap is isometric or not
        /// (SNAPISOPAIR).
        /// </summary>
        private IEnumerable<CadPrompt> IsoplaneBody(CadCommandContext c)
        {
            var plane = (CadIsoplane)Layout.Isoplane;
            var next = (CadIsoplane)(((int)plane + 1) % 3);
            c.Write(CadTexts.Format("ui.main.current-isoplane", plane));
            yield return CadPrompt.ForKeyword(
                CadTexts.Get("ui.main.enter-isometric-plane-setting"),
                new[] { CadTexts.Get("ui.main.left"), CadTexts.Get("ui.main.top"), CadTexts.Get("ui.main.right") },
                next.ToString()
            );

            if (c.Input.Is("Left") || c.Input.Is("Top") || c.Input.Is("Right"))
            {
                int taken =
                    c.Input.Is("Left") ? 0
                    : c.Input.Is("Top") ? 1
                    : 2;
                ChangeDrafting(
                    "SNAPISOPAIR",
                    s => s.Isoplane = taken,
                    v => v.SnapPair = taken,
                    v => v.SnapIsoPair = taken
                );
                c.Write(CadTexts.Format("ui.main.current-isoplane", (CadIsoplane)taken));
            }
        }
    }
}
