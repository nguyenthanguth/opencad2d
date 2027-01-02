using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Media;
using System.Windows.Threading;
using GeometryHelper;
using GeometryHelper.Dxf;

namespace OpenCAD2D.Wpf
{
    /// <summary>What a row of DesignCenter's tree is.</summary>
    public enum DesignCenterNodeKind
    {
        /// <summary>A folder: its folders and the drawings in it.</summary>
        Folder,

        /// <summary>A drawing (a .dwg, .dws, .dwt or .dxf, or one open in the presenter): the kinds of content it holds.</summary>
        Drawing,

        /// <summary>A kind of content of a drawing: Blocks, Layers, Textstyles.</summary>
        Content,

        /// <summary>The row an expander shows before its folder or drawing is read; replaced when it is opened.</summary>
        Placeholder,
    }

    /// <summary>A row of DesignCenter's tree, read as it is opened: a folder's folders and drawings, a drawing's kinds of content.</summary>
    public sealed class DesignCenterNode : ObservableObject
    {
        private readonly DesignCenterViewModel _owner;
        private bool _isExpanded;
        private bool _isSelected;
        private bool _loaded;

        internal DesignCenterNode(
            DesignCenterViewModel owner,
            DesignCenterNode parent,
            DesignCenterNodeKind kind,
            string text,
            string path
        )
        {
            _owner = owner;
            Parent = parent;
            Kind = kind;
            Text = text;
            Path = path;

            if (kind == DesignCenterNodeKind.Folder || kind == DesignCenterNodeKind.Drawing)
            {
                Children.Add(new DesignCenterNode(owner, this, DesignCenterNodeKind.Placeholder, string.Empty, null));
            }
        }

        /// <summary>Gets what the row is.</summary>
        public DesignCenterNodeKind Kind { get; }

        /// <summary>Gets the words of the row: a folder's or drawing's name, or a kind of content as AutoCAD names it (Blocks, Layers).</summary>
        public string Text { get; internal set; }

        /// <summary>Gets the path of the folder or drawing; for a kind of content, that of its drawing; null for a drawing not saved yet.</summary>
        public string Path { get; }

        /// <summary>Gets the kind of content of a Content row; null for another.</summary>
        public CadDesignCenterKind? ContentKind { get; internal set; }

        /// <summary>Gets the row above it; null for a root.</summary>
        public DesignCenterNode Parent { get; }

        /// <summary>Gets the drawing a Drawing or Content row lists, once read; null before, and where it cannot be read.</summary>
        public CadDesignCenterDrawing Drawing { get; internal set; }

        /// <summary>Gets the rows under it.</summary>
        public ObservableCollection<DesignCenterNode> Children { get; } = new ObservableCollection<DesignCenterNode>();

        /// <summary>Gets or sets whether the row is open; opening it reads what is under it.</summary>
        public bool IsExpanded
        {
            get => _isExpanded;
            set
            {
                if (Set(ref _isExpanded, value) && value)
                {
                    EnsureLoaded();
                }
            }
        }

        /// <summary>Gets or sets whether the row is the one selected; selecting it lists its content on the right.</summary>
        public bool IsSelected
        {
            get => _isSelected;
            set
            {
                if (Set(ref _isSelected, value) && value)
                {
                    _owner.Select(this);
                }
            }
        }

        /// <summary>Marks the row as no longer the one selected, without selecting anything: the palette has another selected.</summary>
        internal void Deselect()
        {
            if (_isSelected)
            {
                _isSelected = false;
                Raise(nameof(IsSelected));
            }
        }

        /// <summary>Reads what is under a folder or drawing, once: the folders and drawings of a folder, the kinds of content of a drawing.</summary>
        public void EnsureLoaded()
        {
            if (_loaded || (Kind != DesignCenterNodeKind.Folder && Kind != DesignCenterNodeKind.Drawing))
            {
                return;
            }

            _loaded = true;
            Children.Clear();

            foreach (DesignCenterNode child in _owner.ReadChildren(this))
            {
                Children.Add(child);
            }
        }
    }

    /// <summary>What a row of DesignCenter's list on the right is.</summary>
    public enum DesignCenterItemKind
    {
        /// <summary>A folder.</summary>
        Folder,

        /// <summary>A drawing file.</summary>
        Drawing,

        /// <summary>A kind of content of a drawing.</summary>
        Section,

        /// <summary>A block, layer, style, layout or reference.</summary>
        Item,
    }

    /// <summary>A row of DesignCenter's list: a folder, a drawing, a kind of content or one thing of a drawing, with its picture where it has one.</summary>
    public sealed class DesignCenterItemViewModel : ObservableObject
    {
        private readonly DesignCenterViewModel _owner;
        private ImageSource _picture;
        private bool _pictureMade;

        internal DesignCenterItemViewModel(
            DesignCenterViewModel owner,
            DesignCenterItemKind kind,
            string name,
            string description,
            string path
        )
        {
            _owner = owner;
            Kind = kind;
            Name = name;
            Description = description ?? string.Empty;
            Path = path;
        }

        /// <summary>Gets what the row is.</summary>
        public DesignCenterItemKind Kind { get; }

        /// <summary>Gets the name.</summary>
        public string Name { get; }

        /// <summary>Gets the description shown under the list.</summary>
        public string Description { get; }

        /// <summary>Gets the path of the folder or drawing the row is, or is in; null for a drawing not saved yet.</summary>
        public string Path { get; }

        /// <summary>Gets the kind of content of a Section or Item row.</summary>
        public CadDesignCenterKind? ContentKind { get; internal set; }

        /// <summary>Gets the drawing an Item or Section row is in.</summary>
        public CadDesignCenterDrawing Drawing { get; internal set; }

        /// <summary>The row of the tree a Folder, Drawing or Section row stands for, which a double click selects.</summary>
        internal DesignCenterNode Node { get; set; }

        /// <summary>
        /// Gets the picture of the row, made when it is first asked: a block drawn, a drawing's model space; null for a row with none,
        /// and, for a drawing that has to be read in a window, until it is: the file is then read and drawn on another thread, so that
        /// the window is not held, and <see cref="Picture"/> is raised when the picture is made.
        /// </summary>
        public ImageSource Picture
        {
            get
            {
                if (!_pictureMade)
                {
                    _pictureMade = true;
                    int listing = _owner.Listing;
                    _picture = _owner.PictureOf(
                        this,
                        72,
                        54,
                        picture =>
                        {
                            if (picture != null)
                            {
                                _picture = picture;
                                Raise(nameof(Picture));
                            }
                        },
                        () => listing == _owner.Listing
                    );
                }

                return _picture;
            }
        }

        /// <summary>
        /// Gets the larger picture the preview pane shows; a drawing read in a window is null until its picture is made on another
        /// thread, and <see cref="Preview"/> is raised then. A read of the pane that has not started is not made once the row is no
        /// longer the first one selected, so that rows passed while the readers are busy are not read for it.
        /// </summary>
        public ImageSource Preview => PreviewOf(_owner.Listing);

        private ImageSource PreviewOf(int listing) =>
            _owner.PictureOf(
                this,
                260,
                190,
                picture =>
                {
                    if (picture != null)
                    {
                        Raise(nameof(Preview));
                        _owner.PreviewMade(this);
                    }
                },
                () => listing == _owner.Listing && _owner.IsFirstSelected(this)
            );
    }

    /// <summary>One thing the right-click menu or a double click can do with the rows selected.</summary>
    public sealed class DesignCenterAction
    {
        internal DesignCenterAction(string text, Action run)
        {
            Text = text;
            Run = run;
        }

        /// <summary>Gets the words of the menu item.</summary>
        public string Text { get; }

        /// <summary>Gets what it does.</summary>
        public Action Run { get; }
    }

    /// <summary>
    /// What a drag out of DesignCenter carries, as one text: the path of the drawing, the kind of content and the names, which
    /// the canvas reads back where it is dropped.
    /// </summary>
    public static class DesignCenterDrag
    {
        /// <summary>The name of the data format a drag carries.</summary>
        public const string Format = "OpenCAD2D.DesignCenter";

        /// <summary>Writes the path, the kind (empty for a whole drawing file) and the names as one text.</summary>
        /// <param name="path">The path of the drawing.</param>
        /// <param name="kind">The kind of content; null for the drawing file itself.</param>
        /// <param name="names">The names dragged.</param>
        /// <returns>The text.</returns>
        public static string Write(string path, CadDesignCenterKind? kind, IEnumerable<string> names) =>
            string.Join("\n", new[] { path, kind?.ToString() ?? string.Empty }.Concat(names ?? Array.Empty<string>()));

        /// <summary>Reads what <see cref="Write"/> wrote.</summary>
        /// <param name="text">The text.</param>
        /// <param name="path">Receives the path of the drawing.</param>
        /// <param name="kind">Receives the kind; null for the drawing file itself.</param>
        /// <param name="names">Receives the names.</param>
        /// <returns>Whether the text was one a drag wrote.</returns>
        public static bool TryRead(
            string text,
            out string path,
            out CadDesignCenterKind? kind,
            out IReadOnlyList<string> names
        )
        {
            path = null;
            kind = null;
            names = Array.Empty<string>();
            string[] parts = (text ?? string.Empty).Split('\n');

            if (parts.Length < 2 || parts[0].Length == 0)
            {
                return false;
            }

            if (
                parts[1].Length > 0
                && Enum.TryParse(parts[1], out CadDesignCenterKind parsed)
                && Enum.IsDefined(typeof(CadDesignCenterKind), parsed)
            )
            {
                kind = parsed;
            }
            else if (parts[1].Length > 0)
            {
                return false;
            }

            path = parts[0];
            names = parts.Skip(2).Where(n => n.Length > 0).ToList();
            return true;
        }
    }

    /// <summary>
    /// AutoCAD's DesignCenter palette: Folders, Open Drawings and History tabs over a tree of folders, drawings and their kinds of
    /// content (Blocks, Dimstyles, Layers, Layouts, Linetypes, Multileaderstyles, Tablestyles, Textstyles, Xrefs), a list of what
    /// the one selected holds with its pictures, and a preview and description under it. A block is inserted, a layer, style,
    /// linetype or layout copied into the drawing shown (what it has by the name kept as it is), an external reference attached,
    /// by a double click, the right-click menu or a drag onto the canvas. Back, Forward and Up walk the places visited.
    /// </summary>
    public sealed class DesignCenterViewModel : ObservableObject
    {
        /// <summary>The tabs, in order.</summary>
        public static readonly IReadOnlyList<string> TabNames = new[]
        {
            CadTexts.Get("ui.design-center.folders"),
            CadTexts.Get("ui.design-center.open-drawings"),
            CadTexts.Get("ui.design-center.history"),
        };

        private static readonly string[] DrawingExtensions = { ".dwg", ".dws", ".dwt", ".dxf" };

        private readonly MainViewModel _model;
        private readonly IReadOnlyList<string> _roots;
        private readonly List<string> _back = new List<string>();
        private readonly List<string> _forward = new List<string>();
        private readonly Dictionary<
            (CadDesignCenterDrawing Drawing, int Width, int Height),
            (DxfDatabase Copy, BlockPictures Pictures)
        > _blockPictures =
            new Dictionary<
                (CadDesignCenterDrawing Drawing, int Width, int Height),
                (DxfDatabase Copy, BlockPictures Pictures)
            >();
        private string _tab = TabNames[0];
        private DesignCenterNode _selected;
        private bool _showTree = true;
        private bool _showPreview = true;
        private bool _showDescription = true;
        private string _message = string.Empty;
        private IReadOnlyList<DesignCenterItemViewModel> _selectedItems = Array.Empty<DesignCenterItemViewModel>();
        private bool _walking;
        private string _location = string.Empty;

        /// <summary>Gets or sets the dispatcher of the window that shows the palette, which a drawing is read and drawn off the thread of for its picture; the application's where it is not set, and none (the drawing is read and drawn at once, as there is no window to hold) where there is no application.</summary>
        internal Dispatcher PreviewDispatcher { get; set; }

        private volatile int _listing;

        // The first row selected, set on the thread of the window and read on the thread that decides whether a read is still wanted.
        private volatile DesignCenterItemViewModel _firstSelected;

        /// <summary>Gets a number that changes each time the rows listed are taken out, so that a picture still being read for a row that is gone is not made.</summary>
        internal int Listing => _listing;

        /// <summary>Whether the row is the first one selected, the one the preview pane shows; reads a field only, so that any thread may ask.</summary>
        /// <param name="item">The row.</param>
        internal bool IsFirstSelected(DesignCenterItemViewModel item) => ReferenceEquals(_firstSelected, item);

        /// <summary>Raises <see cref="Preview"/> where the picture of the first row selected has been made on another thread: the preview pane binds the palette's, not the row's.</summary>
        /// <param name="item">The row whose picture was made.</param>
        internal void PreviewMade(DesignCenterItemViewModel item)
        {
            if (_selectedItems.Count > 0 && ReferenceEquals(_selectedItems[0], item))
            {
                Raise(nameof(Preview));
            }
        }

        /// <summary>Makes the palette over the window's view model, its Folders tab rooted at the desktop, the documents folder and the drives.</summary>
        /// <param name="model">The window's view model.</param>
        /// <exception cref="ArgumentNullException">Thrown when the model is null.</exception>
        public DesignCenterViewModel(MainViewModel model)
            : this(model, DefaultRoots()) { }

        /// <summary>Makes the palette with the folders of the Folders tab given, as a test or a host with its own places does.</summary>
        /// <param name="model">The window's view model.</param>
        /// <param name="roots">The folders the Folders tab starts with, in order.</param>
        /// <exception cref="ArgumentNullException">Thrown when the model or the folders are null.</exception>
        public DesignCenterViewModel(MainViewModel model, IEnumerable<string> roots)
        {
            _model = model ?? throw new ArgumentNullException(nameof(model));
            _roots = (roots ?? throw new ArgumentNullException(nameof(roots)))
                .Where(r => CadShareProbe.Shared.Answers(r) && Directory.Exists(r))
                .ToList();
            LoadCommand = new DelegateCommand(_ => LoadRequested?.Invoke(this, EventArgs.Empty));
            BackCommand = new DelegateCommand(_ => Back(), _ => _back.Count > 0);
            ForwardCommand = new DelegateCommand(_ => Forward(), _ => _forward.Count > 0);
            UpCommand = new DelegateCommand(_ => Up(), _ => UpPath() != null);
            SubscribeOpenDocuments(_model, this);
            Refill();
        }

        private static void SubscribeOpenDocuments(MainViewModel model, DesignCenterViewModel viewModel)
        {
            var weak = new WeakReference<DesignCenterViewModel>(viewModel);
            EventHandler onOpenDocumentsChanged = null;
            onOpenDocumentsChanged = (s, e) =>
            {
                if (weak.TryGetTarget(out DesignCenterViewModel target))
                {
                    target.SyncOpenDrawings();
                }
                else
                {
                    model.OpenDocumentsChanged -= onOpenDocumentsChanged;
                }
            };
            model.OpenDocumentsChanged += onOpenDocumentsChanged;
        }

        private void SyncOpenDrawings()
        {
            if (_tab != TabNames[1])
            {
                return;
            }

            IReadOnlyList<CadDocument> open = _model.OpenDocuments;
            var openSet = new HashSet<CadDocument>(open);

            for (int i = Roots.Count - 1; i >= 0; i--)
            {
                CadDocument doc = Roots[i].Drawing?.OpenDocument;
                string expectedPath = doc != null && doc.HasFile ? doc.FileName : null;

                if (
                    doc == null
                    || !openSet.Contains(doc)
                    || !string.Equals(Roots[i].Text, doc.Title, StringComparison.Ordinal)
                    || !string.Equals(Roots[i].Path, expectedPath, StringComparison.OrdinalIgnoreCase)
                )
                {
                    RemoveBlockPicturesOf(Roots[i].Drawing);
                    Roots.RemoveAt(i);
                }
            }

            // Place every open drawing at its sorted index in Roots, keeping existing nodes intact.
            for (int i = 0; i < open.Count; i++)
            {
                CadDocument document = open[i];
                int at = -1;

                for (int j = i; j < Roots.Count; j++)
                {
                    if (ReferenceEquals(Roots[j].Drawing?.OpenDocument, document))
                    {
                        at = j;
                        break;
                    }
                }

                if (at < 0)
                {
                    Roots.Insert(i, OpenDrawingRoot(document));
                }
                else if (at != i)
                {
                    Roots.Move(at, i);
                }
            }

            if (_selected != null)
            {
                CadDocument selectedDoc = _selected.Drawing?.OpenDocument;

                if (selectedDoc != null && !openSet.Contains(selectedDoc))
                {
                    _selected = null;
                    Items.Clear();
                    _listing++;
                    SetSelectedItems(Array.Empty<DesignCenterItemViewModel>());
                    Raise(nameof(Selected));
                }
            }
        }

        private DesignCenterNode OpenDrawingRoot(CadDocument document)
        {
            string title = document.Title;
            return new DesignCenterNode(
                this,
                null,
                DesignCenterNodeKind.Drawing,
                title,
                document.HasFile ? document.FileName : null
            )
            {
                Drawing = CadDesignCenterDrawing.Of(document, title),
            };
        }

        private void RemoveBlockPicturesOf(CadDesignCenterDrawing drawing)
        {
            if (drawing == null || _blockPictures.Count == 0)
            {
                return;
            }

            foreach (var key in _blockPictures.Keys.Where(k => ReferenceEquals(k.Drawing, drawing)).ToList())
            {
                _blockPictures.Remove(key);
            }
        }

        /// <summary>Raised when the Load button asks for a drawing file; the window shows its file dialog and calls <see cref="Load"/>.</summary>
        public event EventHandler LoadRequested;

        /// <summary>Gets the command of the Load button, which raises <see cref="LoadRequested"/>.</summary>
        public System.Windows.Input.ICommand LoadCommand { get; }

        /// <summary>Gets the command of the Back button.</summary>
        public System.Windows.Input.ICommand BackCommand { get; }

        /// <summary>Gets the command of the Forward button.</summary>
        public System.Windows.Input.ICommand ForwardCommand { get; }

        /// <summary>Gets the command of the Up button: the folder above the one shown.</summary>
        public System.Windows.Input.ICommand UpCommand { get; }

        /// <summary>Gets the roots of the tab shown.</summary>
        public ObservableCollection<DesignCenterNode> Roots { get; } = new ObservableCollection<DesignCenterNode>();

        /// <summary>Gets the rows of the list on the right.</summary>
        public ObservableCollection<DesignCenterItemViewModel> Items { get; } =
            new ObservableCollection<DesignCenterItemViewModel>();

        /// <summary>Gets the drawings the History tab lists, the latest first.</summary>
        public IReadOnlyList<string> History => _model.DesignCenterHistory;

        /// <summary>Gets or sets the tab shown: Folders, Open Drawings or History.</summary>
        public string Tab
        {
            get => _tab;
            set
            {
                if (TabNames.Contains(value) && Set(ref _tab, value))
                {
                    _selected = null;
                    Items.Clear();
                    _listing++;
                    SetSelectedItems(Array.Empty<DesignCenterItemViewModel>());
                    Refill();
                    Raise(nameof(Location));
                    RaiseNavigationCommands();
                }
            }
        }

        /// <summary>Gets the row of the tree selected; null for none.</summary>
        public DesignCenterNode Selected => _selected;

        /// <summary>Gets the words in the address line above the list: the path of the folder, drawing or content shown.</summary>
        public string Location => _location;

        /// <summary>Gets or sets whether the tree is shown; off, the list takes the width, as the Tree View Toggle does.</summary>
        public bool ShowTree
        {
            get => _showTree;
            set => Set(ref _showTree, value);
        }

        /// <summary>Gets or sets whether the picture of the row selected is shown under the list.</summary>
        public bool ShowPreview
        {
            get => _showPreview;
            set => Set(ref _showPreview, value);
        }

        /// <summary>Gets or sets whether the description of the row selected is shown under the list.</summary>
        public bool ShowDescription
        {
            get => _showDescription;
            set => Set(ref _showDescription, value);
        }

        /// <summary>Gets what the last action said, as "2 layers added, 1 kept."; empty for nothing.</summary>
        public string Message
        {
            get => _message;
            private set => Set(ref _message, value ?? string.Empty);
        }

        /// <summary>Gets the rows selected in the list.</summary>
        public IReadOnlyList<DesignCenterItemViewModel> SelectedItems => _selectedItems;

        /// <summary>Gets the picture of the first row selected, larger; null for none.</summary>
        public ImageSource Preview => _selectedItems.Count == 0 ? null : _selectedItems[0].Preview;

        /// <summary>Gets the description of the first row selected.</summary>
        public string Description => _selectedItems.Count == 0 ? string.Empty : _selectedItems[0].Description;

        /// <summary>Gets the document the content is copied into; null where none is shown.</summary>
        public CadDocument Document => _model.Document;

        /// <summary>Sets the rows selected in the list, which the preview, the description and the menu act on.</summary>
        /// <param name="items">The rows.</param>
        public void SetSelectedItems(IReadOnlyList<DesignCenterItemViewModel> items)
        {
            _selectedItems = items ?? Array.Empty<DesignCenterItemViewModel>();
            _firstSelected = _selectedItems.Count == 0 ? null : _selectedItems[0];
            Raise(nameof(SelectedItems));
            Raise(nameof(Preview));
            Raise(nameof(Description));
        }

        /// <summary>Lists the drawings open in the presenter again, as the Open Drawings tab shows them; a tab of the others is left as it is.</summary>
        public void RefreshOpenDrawings()
        {
            if (_tab == "Open Drawings")
            {
                SyncOpenDrawings();
            }
        }

        /// <summary>
        /// Load: shows a drawing's content. The Folders tab opens at it, the folders above it opened, the drawing selected; it
        /// is put in History.
        /// </summary>
        /// <param name="path">The path of a drawing file.</param>
        /// <returns>False where the file is not there or is not a drawing's name.</returns>
        public bool Load(string path)
        {
            if (string.IsNullOrEmpty(path) || !CadShareProbe.Shared.FileExists(path) || !IsDrawingFile(path))
            {
                Message = CadTexts.Format("ui.design-center.cannot-find", path);
                return false;
            }

            return NavigateTo(Path.GetFullPath(path), null);
        }

        /// <summary>
        /// Shows a folder, a drawing or one kind of a drawing's content: in the tab shown where it is there (a drawing on the Open
        /// Drawings tab), else on the Folders tab, the nodes above it opened and it selected.
        /// </summary>
        /// <param name="path">The folder or drawing.</param>
        /// <param name="kind">The kind of content to show; null for the folder or drawing itself.</param>
        /// <returns>Whether it was found in the tree.</returns>
        public bool NavigateTo(string path, CadDesignCenterKind? kind)
        {
            // The tab shown is looked in first; an unsaved open drawing lives on Open Drawings, others on Folders.
            DesignCenterNode node = Reveal(path);

            if (node == null && !IsRootedSafe(path) && _tab != TabNames[1])
            {
                Tab = TabNames[1];
                node = Reveal(path);
            }

            if (node == null && _tab != TabNames[0])
            {
                Tab = TabNames[0];
                node = Reveal(path);
            }

            if (node == null)
            {
                Message = CadTexts.Format("ui.design-center.cannot-show", path);
                return false;
            }

            if (kind != null && node.Kind == DesignCenterNodeKind.Drawing)
            {
                node.IsExpanded = true;
                DesignCenterNode content = node.Children.FirstOrDefault(c => c.ContentKind == kind);

                if (content != null)
                {
                    node = content;
                }
            }

            node.IsSelected = true;
            return true;
        }

        /// <summary>Back: shows the place visited before this one.</summary>
        public void Back() => Step(_back, _forward);

        /// <summary>Forward: shows the place Back left.</summary>
        public void Forward() => Step(_forward, _back);

        /// <summary>Up: shows the folder above the one shown, or the folder a drawing is in.</summary>
        public void Up()
        {
            string up = UpPath();

            if (up != null)
            {
                NavigateTo(up, null);
            }
        }

        /// <summary>Reads what the tree holds under a folder or a drawing; used as a row is opened.</summary>
        internal IEnumerable<DesignCenterNode> ReadChildren(DesignCenterNode node)
        {
            if (node.Kind == DesignCenterNodeKind.Folder)
            {
                return ReadFolder(node);
            }

            return ReadDrawing(node);
        }

        /// <summary>A row of the tree selected: the list on the right shows what it holds.</summary>
        internal void Select(DesignCenterNode node)
        {
            // A row selected by code leaves the one selected before it, as the tree does it for a click.
            if (_selected != null && !ReferenceEquals(_selected, node))
            {
                _selected.Deselect();
            }

            _selected = node;
            Items.Clear();
            _listing++;
            string place = null;

            switch (node.Kind)
            {
                case DesignCenterNodeKind.Folder:
                    foreach (DesignCenterItemViewModel item in FolderItems(node))
                    {
                        Items.Add(item);
                    }

                    place = node.Path;
                    break;
                case DesignCenterNodeKind.Drawing:
                    OpenDrawingNode(node);
                    node.EnsureLoaded();

                    foreach (
                        DesignCenterNode section in node.Children.Where(c => c.Kind == DesignCenterNodeKind.Content)
                    )
                    {
                        int count = node.Drawing.Items(section.ContentKind.Value).Count;
                        Items.Add(
                            new DesignCenterItemViewModel(
                                this,
                                DesignCenterItemKind.Section,
                                section.Text,
                                CadTexts.Plural(
                                    "ui.design-center.items",
                                    count,
                                    count.ToString(CultureInfo.InvariantCulture)
                                ),
                                node.Path
                            )
                            {
                                ContentKind = section.ContentKind,
                                Drawing = node.Drawing,
                                Node = section,
                            }
                        );
                    }

                    if (node.Drawing != null)
                    {
                        Note(node.Path);
                    }

                    place = node.Path ?? node.Text;
                    break;
                case DesignCenterNodeKind.Content:
                    foreach (
                        CadDesignCenterItem item in node.Drawing?.Items(node.ContentKind.Value)
                            ?? new CadDesignCenterItem[0]
                    )
                    {
                        Items.Add(
                            new DesignCenterItemViewModel(
                                this,
                                DesignCenterItemKind.Item,
                                item.Name,
                                item.Description,
                                node.Path
                            )
                            {
                                ContentKind = item.Kind,
                                Drawing = node.Drawing,
                            }
                        );
                    }

                    place = (node.Path ?? node.Parent?.Text) + "\\" + node.Text;
                    break;
            }

            if (
                !_walking
                && !string.IsNullOrEmpty(_location)
                && !string.Equals(_location, place, StringComparison.OrdinalIgnoreCase)
            )
            {
                _back.Add(_location);
                _forward.Clear();
            }

            _location = place ?? string.Empty;
            SetSelectedItems(Array.Empty<DesignCenterItemViewModel>());
            Raise(nameof(Selected));
            Raise(nameof(Location));
            RaiseNavigationCommands();
        }

        /// <summary>
        /// The picture of a row: a block drawn, a drawing's model space; null for a row with none, or one that cannot be drawn. A
        /// drawing is kept after it is read, and in a window is read and drawn on another thread: null then, and the picture is
        /// given to <paramref name="drawn"/> on the thread of the window when it is made (see <see cref="XrefPreviewCache.Drawing"/>).
        /// </summary>
        internal ImageSource PictureOf(
            DesignCenterItemViewModel item,
            int width,
            int height,
            Action<ImageSource> drawn = null,
            Func<bool> wanted = null
        )
        {
            try
            {
                CadFonts fonts = _model.Document?.Fonts;

                if (item.Kind == DesignCenterItemKind.Drawing && item.Path != null)
                {
                    return XrefPreviewCache.Drawing(item.Path, fonts, width, height, PreviewDispatcher, drawn, wanted);
                }

                if (item.Kind == DesignCenterItemKind.Item && item.ContentKind == CadDesignCenterKind.Blocks)
                {
                    return PicturesFor(item.Drawing, fonts, width, height).Draw(item.Name);
                }
            }
            catch (Exception exception)
                when (exception is ArgumentException
                    || exception is InvalidOperationException
                    || exception is IOException
                    || exception is NotSupportedException
                    || exception is FormatException
                )
            {
                GeometryHelperLog.Debug("DesignCenterViewModel: no picture of " + item.Name + ": " + exception.Message);
            }

            return null;
        }

        internal BlockPictures PicturesFor(CadDesignCenterDrawing drawing, CadFonts fonts, int width, int height)
        {
            DxfDatabase working = drawing.WorkingCopy();
            var key = (drawing, width, height);

            if (!_blockPictures.TryGetValue(key, out var cached) || !ReferenceEquals(cached.Copy, working))
            {
                cached = (working, new BlockPictures(working, fonts, width, height));
                _blockPictures[key] = cached;
            }

            return cached.Pictures;
        }

        /// <summary>What a double click does on a row: a folder, drawing or kind is shown, a block inserted, a layer, style, linetype or layout copied in, a reference attached.</summary>
        /// <param name="item">The row.</param>
        public void Activate(DesignCenterItemViewModel item)
        {
            if (item == null)
            {
                return;
            }

            switch (item.Kind)
            {
                case DesignCenterItemKind.Folder:
                case DesignCenterItemKind.Drawing:
                case DesignCenterItemKind.Section:
                    if (item.Node != null)
                    {
                        Show(item.Node);
                    }

                    break;
                default:
                    ActionsFor(new[] { item }).FirstOrDefault()?.Run();
                    break;
            }
        }

        /// <summary>Selects a row of the tree, the rows above it opened, as the tree does for a click on it.</summary>
        private static void Show(DesignCenterNode node)
        {
            for (DesignCenterNode above = node.Parent; above != null; above = above.Parent)
            {
                above.IsExpanded = true;
            }

            node.IsSelected = true;
        }

        /// <summary>
        /// The things the right-click menu offers for rows: for blocks Insert Block and Insert Block… (the Blocks palette) and
        /// Add Block Definition; for a layer, linetype, style or layout Add Layer(s), Load Linetype(s) and the like; for an
        /// external reference Attach Xref; for a drawing file Open in Application Window, Insert as Block and Attach as Xref.
        /// The first is what a double click does.
        /// </summary>
        /// <param name="items">The rows selected, of one kind.</param>
        /// <returns>The actions, empty where none is offered.</returns>
        public IReadOnlyList<DesignCenterAction> ActionsFor(IReadOnlyList<DesignCenterItemViewModel> items)
        {
            var actions = new List<DesignCenterAction>();

            if (
                items == null
                || items.Count == 0
                || items.Any(i => i.Kind != items[0].Kind || i.ContentKind != items[0].ContentKind)
            )
            {
                return actions;
            }

            DesignCenterItemViewModel first = items[0];
            string[] names = items.Select(i => i.Name).ToArray();
            bool document = _model.Document != null;

            switch (first.Kind)
            {
                case DesignCenterItemKind.Drawing:
                    actions.Add(
                        new DesignCenterAction(CadTexts.Get("ui.design-center.open-in-application-window"), () =>
                            _model.Open(first.Path)
                        )
                    );

                    if (document)
                    {
                        actions.Add(
                            new DesignCenterAction(CadTexts.Get("ui.design-center.insert-as-block"), () =>
                                _model.InsertFromDesignCenter(first.Path, null, null, false)
                            )
                        );
                        actions.Add(
                            new DesignCenterAction(CadTexts.Get("ui.design-center.attach-as-xref"), () =>
                                _model.AttachFromDesignCenter(first.Path)
                            )
                        );
                    }

                    actions.Add(
                        new DesignCenterAction(CadTexts.Get("ui.design-center.load-into-content-area"), () =>
                            NavigateTo(first.Path, null)
                        )
                    );
                    break;
                case DesignCenterItemKind.Item
                    when document && first.Drawing != null && first.ContentKind == CadDesignCenterKind.Blocks:
                    actions.Add(
                        new DesignCenterAction(CadTexts.Get("ui.design-center.insert-block"), () =>
                            Insert(first, false)
                        )
                    );
                    actions.Add(
                        new DesignCenterAction(CadTexts.Get("ui.design-center.insert-block-2"), () =>
                            Insert(first, true)
                        )
                    );
                    actions.Add(
                        new DesignCenterAction(CadTexts.Get("ui.design-center.add-block-definition"), () =>
                            Add(first.Drawing, CadDesignCenterKind.Blocks, names)
                        )
                    );
                    break;
                case DesignCenterItemKind.Item when document && first.ContentKind == CadDesignCenterKind.Xrefs:
                    actions.Add(
                        new DesignCenterAction(CadTexts.Get("ui.design-center.attach-xref"), () =>
                            _model.AttachFromDesignCenter(
                                first.Drawing.Database.BlockTable.Has(first.Name) ? ResolveXref(first) : null
                            )
                        )
                    );
                    break;
                case DesignCenterItemKind.Item when document && first.ContentKind != null:
                    CadDesignCenterKind kind = first.ContentKind.Value;
                    actions.Add(new DesignCenterAction(AddText(kind), () => Add(first.Drawing, kind, names)));
                    break;
            }

            return actions;
        }

        /// <summary>
        /// The menu item that makes a tool palette of blocks, which the right-click menu offers after the actions of <see cref="ActionsFor"/>:
        /// Create Tool Palette of Blocks for a drawing file or the Blocks of a drawing (a block tool for each block it has), and Create Tool
        /// Palette for blocks chosen (a block tool for each, the drawing as its source). The palette is named for the drawing.
        /// </summary>
        /// <param name="items">The rows selected, of one kind.</param>
        /// <returns>The action; null where the rows are not a drawing file, its Blocks or blocks of a drawing saved.</returns>
        public DesignCenterAction ToolPaletteActionFor(IReadOnlyList<DesignCenterItemViewModel> items)
        {
            if (
                items == null
                || items.Count == 0
                || items[0].Path == null
                || items.Any(i => i.Kind != items[0].Kind || i.ContentKind != items[0].ContentKind)
            )
            {
                return null;
            }

            DesignCenterItemViewModel first = items[0];
            string path = first.Path;

            if (
                first.Kind == DesignCenterItemKind.Drawing
                || (first.Kind == DesignCenterItemKind.Section && first.ContentKind == CadDesignCenterKind.Blocks)
            )
            {
                return new DesignCenterAction(CadTexts.Get("ui.design-center.create-tool-palette-of-blocks"), () =>
                    _model.CreateToolPaletteOfBlocks(path)
                );
            }

            if (first.Kind == DesignCenterItemKind.Item && first.ContentKind == CadDesignCenterKind.Blocks)
            {
                string[] names = items.Select(i => i.Name).ToArray();
                return new DesignCenterAction(CadTexts.Get("ui.design-center.create-tool-palette"), () =>
                    _model.CreateToolPaletteOfBlocks(path, names)
                );
            }

            return null;
        }

        /// <summary>
        /// Copies items into the drawing shown: layers, linetypes, styles, block definitions and layouts, those it has by the name
        /// kept as they are; one undo step. The result is said in <see cref="Message"/>.
        /// </summary>
        /// <param name="from">The drawing the items are in.</param>
        /// <param name="kind">The kind of content.</param>
        /// <param name="names">The names.</param>
        /// <returns>What was added, kept and what failed; null where no drawing is shown.</returns>
        public CadDesignCenterResult Add(
            CadDesignCenterDrawing from,
            CadDesignCenterKind kind,
            IEnumerable<string> names
        )
        {
            CadDocument document = _model.Document;

            if (document == null || from == null)
            {
                return null;
            }

            CadDesignCenterResult result = CadDesignCenter.Add(document, from, kind, names);
            Message = Say(result, kind);
            _model.SayFromDesignCenter(Message);
            return result;
        }

        /// <summary>
        /// Adds what a drag carried into the drawing, as <see cref="MainViewModel.DropFromDesignCenter"/> does: the same copies
        /// as the right-click menu.
        /// </summary>
        /// <param name="text">What <see cref="DesignCenterDrag.Write"/> wrote.</param>
        /// <returns>Whether the text was one a drag wrote.</returns>
        public bool Drop(string text) => _model.DropFromDesignCenter(text, null);

        /// <summary>Gets what a drag of the rows selected carries; null for rows that cannot be dragged (a folder, a kind, a drawing not saved yet).</summary>
        /// <param name="items">The rows.</param>
        /// <returns>The text for the drag data.</returns>
        public string DragText(IReadOnlyList<DesignCenterItemViewModel> items)
        {
            if (items == null || items.Count == 0 || items[0].Path == null)
            {
                return null;
            }

            switch (items[0].Kind)
            {
                case DesignCenterItemKind.Drawing:
                    return DesignCenterDrag.Write(items[0].Path, null, new string[0]);
                case DesignCenterItemKind.Item when items[0].ContentKind != null:
                    return DesignCenterDrag.Write(
                        items[0].Path,
                        items[0].ContentKind,
                        items.Where(i => i.ContentKind == items[0].ContentKind).Select(i => i.Name)
                    );
                default:
                    return null;
            }
        }

        private static string Say(CadDesignCenterResult result, CadDesignCenterKind kind)
        {
            var said = new List<string>();

            if (result.Added.Count > 0)
            {
                int added = result.Added.Count;
                said.Add(
                    kind == CadDesignCenterKind.Layers ? CadTexts.Plural("ui.design-center.layers-added", added)
                    : kind == CadDesignCenterKind.Blocks ? CadTexts.Plural("ui.design-center.blocks-added", added)
                    : CadTexts.Plural("ui.design-center.items-added", added)
                );
            }

            if (result.Kept.Count > 0)
            {
                said.Add(
                    CadTexts.Format(
                        "ui.design-center.kept-as-the-drawing-has-them",
                        result.Kept.Count.ToString(CultureInfo.InvariantCulture)
                    )
                );
            }

            said.AddRange(result.Failed);
            return said.Count == 0
                ? CadTexts.Get("ui.design-center.nothing-was-added")
                : CadTexts.Join(said.Aggregate((line, next) => CadTexts.Join(line, ", ", next)), ".");
        }

        /// <summary>
        /// Inserts a block from a saved drawing file through <see cref="MainViewModel.InsertFromDesignCenter"/>, or from an
        /// unsaved open drawing through <see cref="MainViewModel.InsertFromOpenDrawing"/>: INSERT copies the definition in as part
        /// of its own undo step, with the Blocks palette shown first for Insert Block….
        /// </summary>
        private void Insert(DesignCenterItemViewModel item, bool palette)
        {
            if (item.Path != null)
            {
                _model.InsertFromDesignCenter(item.Path, item.Name, null, palette);
            }
            else if (item.Drawing != null)
            {
                _model.InsertFromOpenDrawing(item.Drawing, item.Name, palette);
            }
        }

        private static string AddText(CadDesignCenterKind kind)
        {
            switch (kind)
            {
                case CadDesignCenterKind.Blocks:
                    return CadTexts.Get("ui.design-center.add-block-definition");
                case CadDesignCenterKind.Dimstyles:
                    return CadTexts.Get("ui.design-center.add-dimstyle-s");
                case CadDesignCenterKind.Layers:
                    return CadTexts.Get("ui.design-center.add-layer-s");
                case CadDesignCenterKind.Layouts:
                    return CadTexts.Get("ui.design-center.add-layout-s");
                case CadDesignCenterKind.Linetypes:
                    return CadTexts.Get("ui.design-center.load-linetype-s");
                case CadDesignCenterKind.Multileaderstyles:
                    return CadTexts.Get("ui.design-center.add-multileaderstyle-s");
                case CadDesignCenterKind.Tablestyles:
                    return CadTexts.Get("ui.design-center.add-tablestyle-s");
                default:
                    return CadTexts.Get("ui.design-center.add-textstyle-s");
            }
        }

        /// <summary>The kinds of content in the order of AutoCAD's tree.</summary>
        internal static readonly CadDesignCenterKind[] Kinds = (CadDesignCenterKind[])
            Enum.GetValues(typeof(CadDesignCenterKind));

        private static string KindName(CadDesignCenterKind kind) => kind.ToString();

        /// <summary>The file an external reference of a drawing is, as the drawing says it; null where it has no path.</summary>
        private static string ResolveXref(DesignCenterItemViewModel item)
        {
            string path = item.Drawing.Database.BlockTable[item.Name].PathName;

            if (string.IsNullOrEmpty(path) || CadTrueTypeFonts.HasInvalidPathChars(path))
            {
                return null;
            }

            string folder = CadPaths.SafeDirectoryName(item.Path);
            string full = Path.IsPathRooted(path) || folder.Length == 0 ? path : Path.Combine(folder, path);
            string resolved = CadPaths.TryFullPath(full);
            return CadShareProbe.Shared.FileExists(resolved) ? resolved : null;
        }

        private static IEnumerable<string> DefaultRoots()
        {
            var roots = new List<string>
            {
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            };

            try
            {
                roots.AddRange(DriveInfo.GetDrives().Where(d => d.IsReady).Select(d => d.RootDirectory.FullName));
            }
            catch (IOException exception)
            {
                GeometryHelperLog.Debug("DesignCenterViewModel: the drives were not listed: " + exception.Message);
            }

            return roots;
        }

        private static bool IsDrawingFile(string path) =>
            DrawingExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

        private void Refill()
        {
            _blockPictures.Clear();
            Roots.Clear();

            switch (_tab)
            {
                case "Open Drawings":
                    foreach (CadDocument document in _model.OpenDocuments)
                    {
                        Roots.Add(OpenDrawingRoot(document));
                    }

                    break;
                case "History":
                    foreach (
                        string path in _model.DesignCenterHistory.Where(p =>
                            CadShareProbe.Shared.Answers(p) && File.Exists(p)
                        )
                    )
                    {
                        Roots.Add(
                            new DesignCenterNode(this, null, DesignCenterNodeKind.Drawing, Path.GetFileName(path), path)
                        );
                    }

                    break;
                default:
                    foreach (string root in _roots)
                    {
                        string name = Path.GetFileName(
                            root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                        );
                        Roots.Add(
                            new DesignCenterNode(
                                this,
                                null,
                                DesignCenterNodeKind.Folder,
                                name.Length == 0 ? root : name,
                                Path.GetFullPath(root)
                            )
                        );
                    }

                    break;
            }
        }

        private IEnumerable<DesignCenterNode> ReadFolder(DesignCenterNode node)
        {
            foreach (string folder in Entries(node.Path, true))
            {
                yield return new DesignCenterNode(
                    this,
                    node,
                    DesignCenterNodeKind.Folder,
                    Path.GetFileName(folder),
                    folder
                );
            }

            foreach (string file in Entries(node.Path, false))
            {
                yield return new DesignCenterNode(
                    this,
                    node,
                    DesignCenterNodeKind.Drawing,
                    Path.GetFileName(file),
                    file
                );
            }
        }

        private IEnumerable<DesignCenterNode> ReadDrawing(DesignCenterNode node)
        {
            OpenDrawingNode(node);

            if (node.Drawing == null)
            {
                yield break;
            }

            foreach (CadDesignCenterKind kind in Kinds)
            {
                yield return new DesignCenterNode(this, node, DesignCenterNodeKind.Content, KindName(kind), node.Path)
                {
                    ContentKind = kind,
                    Drawing = node.Drawing,
                };
            }
        }

        /// <summary>Reads the drawing of a Drawing row once; a file that cannot be read is said and the row left without content.</summary>
        private void OpenDrawingNode(DesignCenterNode node)
        {
            if (node.Drawing != null || node.Path == null)
            {
                return;
            }

            try
            {
                node.Drawing = CadDesignCenterDrawing.Open(node.Path);
            }
            catch (Exception exception)
                when (exception is IOException
                    || exception is UnauthorizedAccessException
                    || exception is ArgumentException
                    || exception is NotSupportedException
                    || exception is FormatException
                    || exception is InvalidDataException
                )
            {
                GeometryHelperLog.Warn("DesignCenterViewModel: the drawing " + node.Path + " was not read.", exception);
                Message = CadTexts.Format("ui.design-center.cannot-read", node.Text, exception.Message);
            }
        }

        /// <summary>The folders (or drawing files) in a folder, in ordinal order of the names, hidden and system ones left out; none where the folder cannot be read.</summary>
        private static IEnumerable<string> Entries(string folder, bool folders)
        {
            try
            {
                IEnumerable<string> found = folders
                    ? Directory
                        .GetDirectories(folder)
                        .Where(d =>
                            (new DirectoryInfo(d).Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0
                        )
                    : Directory.GetFiles(folder).Where(IsDrawingFile);
                return found
                    .OrderBy(p => Path.GetFileName(p), StringComparer.OrdinalIgnoreCase)
                    .ThenBy(p => Path.GetFileName(p), StringComparer.Ordinal)
                    .ToList();
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                return Array.Empty<string>();
            }
        }

        private IEnumerable<DesignCenterItemViewModel> FolderItems(DesignCenterNode folder)
        {
            folder.EnsureLoaded();

            foreach (DesignCenterNode child in folder.Children.Where(c => c.Kind != DesignCenterNodeKind.Placeholder))
            {
                if (child.Kind == DesignCenterNodeKind.Folder)
                {
                    yield return new DesignCenterItemViewModel(
                        this,
                        DesignCenterItemKind.Folder,
                        child.Text,
                        child.Path,
                        child.Path
                    )
                    {
                        Node = child,
                    };
                    continue;
                }

                string details = string.Empty;

                try
                {
                    var info = new FileInfo(child.Path);
                    details = CadTexts.Format(
                        "ui.design-center.kb",
                        (info.Length / 1024).ToString(CultureInfo.InvariantCulture),
                        info.LastWriteTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)
                    );
                }
                catch (Exception ex)
                    when (ex is IOException
                        || ex is UnauthorizedAccessException
                        || ex is ArgumentException
                        || ex is NotSupportedException
                    )
                {
                    details = string.Empty;
                }

                yield return new DesignCenterItemViewModel(
                    this,
                    DesignCenterItemKind.Drawing,
                    child.Text,
                    details,
                    child.Path
                )
                {
                    Node = child,
                };
            }
        }

        /// <summary>Opens the nodes of the Folders tab down to a path: the longest root it is under, then each folder on the way; null where it is not found.</summary>
        private DesignCenterNode Reveal(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return null;
            }

            DesignCenterNode unsaved = Roots.FirstOrDefault(r =>
                r.Path == null && string.Equals(r.Text, path, StringComparison.OrdinalIgnoreCase)
            );

            if (unsaved != null)
            {
                return unsaved;
            }

            string full = CadPaths.TryFullPath(path);

            if (full == null)
            {
                return null;
            }

            DesignCenterNode node = Roots
                .Where(r => Under(r.Path, full))
                .OrderByDescending(r => r.Path.Length)
                .FirstOrDefault();

            string target = TrimPathEnd(full);
            while (node != null && !string.Equals(TrimPathEnd(node.Path), target, StringComparison.OrdinalIgnoreCase))
            {
                node.IsExpanded = true;
                node = node.Children.FirstOrDefault(c =>
                    c.Kind != DesignCenterNodeKind.Placeholder && Under(c.Path, full)
                );
            }

            return node;
        }

        private static string TrimPathEnd(string path) =>
            path == null ? null : path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

        private static bool Under(string folder, string path) =>
            folder != null
            && (
                string.Equals(folder.TrimEnd('\\', '/'), path.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase)
                || path.StartsWith(
                    folder.TrimEnd('\\', '/') + Path.DirectorySeparatorChar,
                    StringComparison.OrdinalIgnoreCase
                )
            );

        private string UpPath()
        {
            DesignCenterNode node = _selected;

            if (node == null)
            {
                return null;
            }

            // A kind of content goes up to its drawing, a drawing or a folder to the folder it is in.
            if (node.Kind == DesignCenterNodeKind.Content)
            {
                return node.Path;
            }

            string up = node.Path == null ? null : Path.GetDirectoryName(node.Path.TrimEnd('\\', '/'));
            return string.IsNullOrEmpty(up) ? null : up;
        }

        private void Step(List<string> from, List<string> to)
        {
            if (from.Count == 0)
            {
                return;
            }

            string place = from[from.Count - 1];
            from.RemoveAt(from.Count - 1);

            if (!string.IsNullOrEmpty(_location))
            {
                to.Add(_location);
            }

            _walking = true;

            try
            {
                int slash = place.LastIndexOf('\\');
                string tail = slash >= 0 ? place.Substring(slash + 1) : string.Empty;
                string head = slash >= 0 ? place.Substring(0, slash) : string.Empty;

                if (
                    slash >= 0
                    && Enum.TryParse(tail, out CadDesignCenterKind kind)
                    && Enum.IsDefined(typeof(CadDesignCenterKind), kind)
                    && (
                        File.Exists(head)
                        || _model.OpenDocuments.Any(d =>
                            !d.HasFile && string.Equals(d.Title, head, StringComparison.OrdinalIgnoreCase)
                        )
                    )
                )
                {
                    NavigateTo(head, kind);
                }
                else
                {
                    NavigateTo(place, null);
                }
            }
            finally
            {
                _walking = false;
            }

            RaiseNavigationCommands();
        }

        private void RaiseNavigationCommands() =>
            DelegateCommand.RaiseCanExecuteChanged(BackCommand, ForwardCommand, UpCommand);

        private void Note(string path)
        {
            if (path != null)
            {
                _model.NoteDesignCenterVisit(path);
                Raise(nameof(History));
            }
        }

        private static bool IsRootedSafe(string path)
        {
            try
            {
                return !string.IsNullOrEmpty(path) && Path.IsPathRooted(path);
            }
            catch (ArgumentException)
            {
                return false;
            }
        }
    }
}
