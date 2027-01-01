using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Windows.Input;

namespace OpenCAD2D.Wpf
{
    /// <summary>Which list of folders a node of the Files tree belongs to, for Add, Remove, Move Up and Move Down.</summary>
    internal enum OptionsFileList
    {
        None,
        Support,
        Font,
        Trusted,
    }

    /// <summary>What Browse... does on a node of the Files tree.</summary>
    internal enum OptionsFileBrowse
    {
        None,

        /// <summary>A folder is chosen and becomes the value.</summary>
        Folder,

        /// <summary>A file is chosen and its full path becomes the value.</summary>
        File,

        /// <summary>A font file is chosen and its name becomes the value.</summary>
        FontFile,

        /// <summary>A python.exe is chosen and becomes the Python.</summary>
        Python,

        /// <summary>The folder the node shows is opened in Explorer.</summary>
        Open,
    }

    /// <summary>
    /// A node of the tree of the Files tab, as AutoCAD 2021's Options shows its search paths, file names and file locations: a
    /// folder-icon node that holds others, or a page-icon entry (a folder, a file or a value). A node AutoCAD has and
    /// OpenCAD2D does not use yet is <see cref="IsDisabled"/>, drawn grey. An entry that holds a setting can be edited in
    /// place; <see cref="Text"/> shows its value, or what stands for it where it is empty.
    /// </summary>
    public sealed class OptionsFileNode : ObservableObject
    {
        private readonly string _label;
        private readonly Action<OptionsFileNode> _selected;
        private readonly Action<OptionsFileNode, string> _edited;
        private bool _expanded;
        private bool _isSelected;
        private bool _editing;
        private string _editText = string.Empty;

        internal OptionsFileNode(
            string label,
            bool isGroup,
            Action<OptionsFileNode> selected,
            Action<OptionsFileNode, string> edited
        )
        {
            _label = label ?? string.Empty;
            IsGroup = isGroup;
            _selected = selected;
            _edited = edited;
            EditCommand = new DelegateCommand(_ => BeginEdit());
        }

        /// <summary>Gets what the node is called: "Support File Search Path"; for an entry, what it shows by default.</summary>
        public string Label => _label;

        /// <summary>Gets what the tree shows: the label of a node, the value of an entry that holds one or what stands for it where it is empty.</summary>
        public string Text =>
            TextOf != null ? TextOf()
            : Read != null ? (HasValue ? Read() : Placeholder)
            : _label;

        /// <summary>Gets the line under the tree while the node is selected: what the node is and how it works; a node with none gives its parent's.</summary>
        public string Help => HelpOf != null ? HelpOf() : Parent?.Help ?? string.Empty;

        /// <summary>Gets whether the node holds others (the folder icon); an entry has the page icon.</summary>
        public bool IsGroup { get; }

        /// <summary>Gets whether AutoCAD has the node and OpenCAD2D does not use it yet: drawn grey, nothing to change.</summary>
        public bool IsDisabled { get; internal set; }

        /// <summary>Gets whether the node is one of OpenCAD2D's own, with no twin in AutoCAD: marked with the OpenCAD2D chip.</summary>
        public bool IsOpenCAD2D { get; internal set; }

        /// <summary>Gets whether the entry shows a value that cannot be changed here: a default folder, the Startup Suite.</summary>
        public bool IsReadOnly { get; internal set; }

        /// <summary>Gets whether the entry holds a setting that is empty, so that <see cref="Text"/> is the words that stand for it.</summary>
        public bool IsPlaceholder => Read != null && !HasValue;

        /// <summary>Gets whether the entry can be edited in place: it holds a setting and is not disabled.</summary>
        public bool IsEditable => Write != null && !IsDisabled && !IsReadOnly;

        /// <summary>Gets the nodes under this one.</summary>
        public ObservableCollection<OptionsFileNode> Children { get; } = new ObservableCollection<OptionsFileNode>();

        /// <summary>Gets the node this one is under; null for the first level.</summary>
        public OptionsFileNode Parent { get; internal set; }

        /// <summary>Gets or sets whether the node is open, its children shown.</summary>
        public bool IsExpanded
        {
            get => _expanded;
            set => Set(ref _expanded, value);
        }

        /// <summary>Gets or sets whether the node is the one selected; selecting it tells the Files tab, whose buttons follow it.</summary>
        public bool IsSelected
        {
            get => _isSelected;
            set
            {
                if (Set(ref _isSelected, value) && value)
                {
                    _selected?.Invoke(this);
                }
            }
        }

        /// <summary>Gets whether the entry is being edited in place, its <see cref="EditText"/> in a box.</summary>
        public bool IsEditing
        {
            get => _editing;
            private set => Set(ref _editing, value);
        }

        /// <summary>Gets or sets the text of the box while the entry is being edited.</summary>
        public string EditText
        {
            get => _editText;
            set => Set(ref _editText, value ?? string.Empty);
        }

        /// <summary>Gets the command that starts editing the entry in place (a double click); it does nothing for an entry that cannot be edited.</summary>
        public ICommand EditCommand { get; }

        /// <summary>Takes the text of the box as the entry's value and stops editing; nothing where the entry is not being edited.</summary>
        public void CommitEdit()
        {
            if (!IsEditing)
            {
                return;
            }

            IsEditing = false;
            _edited?.Invoke(this, EditText.Trim());
        }

        /// <summary>Stops editing and keeps the value the entry had.</summary>
        public void CancelEdit() => IsEditing = false;

        internal Func<string> TextOf { get; set; }

        internal Func<string> Read { get; set; }

        internal Action<string> Write { get; set; }

        internal string Placeholder { get; set; } = string.Empty;

        internal Func<string> HelpOf { get; set; }

        internal OptionsFileList List { get; set; }

        internal object Row { get; set; }

        internal OptionsFileBrowse Browse { get; set; }

        internal string BrowseFilter { get; set; }

        internal string OpenPath { get; set; }

        internal bool HasValue => !string.IsNullOrEmpty(Read?.Invoke());

        internal void Refresh()
        {
            Raise(nameof(Text));
            Raise(nameof(IsPlaceholder));
            Raise(nameof(Help));
        }

        private void BeginEdit()
        {
            if (IsEditable)
            {
                EditText = Read?.Invoke() ?? string.Empty;
                IsEditing = true;
            }
        }

        /// <inheritdoc/>
        public override string ToString() => Text;
    }

    // The Files tab: the tree of search paths, file names and file locations of AutoCAD 2021's Options, over the stores the
    // window already had (the support, font and trusted folders, the font and template settings, Python), and the buttons that
    // work on the node selected.
    public sealed partial class GlobalSettingsViewModel
    {
        internal static string NotAvailable => CadTexts.Get("ui.global-settings.not-available-in-opencad2d-yet");

        private OptionsFileNode _fileSelected;
        private bool _loading;

        /// <summary>Gets the first level of the Files tab's tree, in the order of AutoCAD 2021's, with OpenCAD2D's own nodes among them.</summary>
        public ObservableCollection<OptionsFileNode> FileNodes { get; } = new ObservableCollection<OptionsFileNode>();

        /// <summary>Gets the node selected in the tree; null for none.</summary>
        public OptionsFileNode SelectedFileNode => _fileSelected;

        /// <summary>Gets the line under the tree: what the node selected is.</summary>
        public string FilesHelp => _fileSelected?.Help ?? string.Empty;

        /// <summary>Gets the command of Browse...: chooses a folder or a file for the entry selected, or opens the folder of a read-only entry in Explorer; off where neither applies.</summary>
        public ICommand FileBrowseCommand { get; private set; }

        /// <summary>Gets the command of Add...: chooses a folder and adds it to the list the node selected belongs to (Support File Search Path, Font File Search Path, Trusted Locations).</summary>
        public ICommand FileAddCommand { get; private set; }

        /// <summary>Gets the command of Remove: takes the selected folder out of its list, or empties the setting the selected entry holds.</summary>
        public ICommand FileRemoveCommand { get; private set; }

        /// <summary>Gets the command of Move Up: the selected folder goes one place earlier in its list.</summary>
        public ICommand FileMoveUpCommand { get; private set; }

        /// <summary>Gets the command of Move Down: the selected folder goes one place later in its list.</summary>
        public ICommand FileMoveDownCommand { get; private set; }

        /// <summary>Gets or sets how the window asks for a folder: its path, or null where none was chosen. Null, as in a test that sets nothing, chooses none.</summary>
        public Func<string> BrowseFolder { get; set; }

        /// <summary>Gets or sets how the window asks for a file, given the filter of the dialog ("Font mapping files|*.fmp|All files|*.*"): its path, or null where none was chosen.</summary>
        public Func<string, string> BrowseFile { get; set; }

        private void MakeFileCommands()
        {
            FileBrowseCommand = new DelegateCommand(_ => BrowseNode(_fileSelected), _ => CanBrowseNode(_fileSelected));
            FileAddCommand = new DelegateCommand(
                _ => AddToList(_fileSelected),
                _ => _fileSelected?.List > OptionsFileList.None
            );
            FileRemoveCommand = new DelegateCommand(_ => RemoveNode(_fileSelected), _ => CanRemoveNode(_fileSelected));
            FileMoveUpCommand = new DelegateCommand(
                _ => MoveNode(_fileSelected, -1),
                _ => CanMoveNode(_fileSelected, -1)
            );
            FileMoveDownCommand = new DelegateCommand(
                _ => MoveNode(_fileSelected, 1),
                _ => CanMoveNode(_fileSelected, 1)
            );
        }

        private void RaiseFileCommands()
        {
            Raise(nameof(SelectedFileNode));
            Raise(nameof(FilesHelp));
            ((DelegateCommand)FileBrowseCommand).RaiseCanExecuteChanged();
            ((DelegateCommand)FileAddCommand).RaiseCanExecuteChanged();
            ((DelegateCommand)FileRemoveCommand).RaiseCanExecuteChanged();
            ((DelegateCommand)FileMoveUpCommand).RaiseCanExecuteChanged();
            ((DelegateCommand)FileMoveDownCommand).RaiseCanExecuteChanged();
        }

        private void OnFileSelected(OptionsFileNode node)
        {
            if (_fileSelected != null && _fileSelected != node)
            {
                _fileSelected.IsSelected = false;
            }

            _fileSelected = node;
            RaiseFileCommands();
        }

        private void OnFileEdited(OptionsFileNode node, string value)
        {
            SetNodeValue(node, value);
        }

        private OptionsFileNode Node(string label, bool isGroup, string help = null, bool expanded = false)
        {
            var node = new OptionsFileNode(label, isGroup, OnFileSelected, OnFileEdited) { IsExpanded = expanded };

            if (help != null)
            {
                node.HelpOf = () => help;
            }

            return node;
        }

        private static OptionsFileNode Under(OptionsFileNode parent, params OptionsFileNode[] children)
        {
            foreach (OptionsFileNode child in children)
            {
                child.Parent = parent;
                parent.Children.Add(child);
            }

            return parent;
        }

        private OptionsFileNode Grey(string label)
        {
            OptionsFileNode node = Node(label, true, NotAvailable);
            node.IsDisabled = true;
            return node;
        }

        /// <summary>A node that holds one entry, the value of a setting: AutoCAD's "Alternate Font File" with the file under it.</summary>
        private OptionsFileNode ValueNode(
            string label,
            string help,
            Func<string> read,
            Action<string> write,
            string placeholder,
            OptionsFileBrowse browse,
            string filter = null,
            bool isOwn = false,
            bool expanded = false
        )
        {
            OptionsFileNode group = Node(label, true, help, expanded);
            group.IsOpenCAD2D = isOwn;
            OptionsFileNode entry = Node(string.Empty, false);
            entry.Read = read;
            entry.Write = write;
            entry.Placeholder = placeholder;
            entry.Browse = browse;
            entry.BrowseFilter = filter;
            return Under(group, entry);
        }

        /// <summary>The same, over a row of the page that held the setting: a value the row refuses is said in the notice.</summary>
        private OptionsFileNode RowNode(
            string label,
            string help,
            GlobalSettingRow row,
            string placeholder,
            OptionsFileBrowse browse,
            string filter = null,
            bool expanded = false
        ) =>
            ValueNode(
                label,
                help,
                () => row.Value,
                v =>
                {
                    row.Value = v;
                    Notice = row.HasError ? row.Error : string.Empty;
                },
                placeholder,
                browse,
                filter,
                false,
                expanded
            );

        /// <summary>An entry that shows a value and nothing can change it, with Browse... opening its folder where it is one.</summary>
        private OptionsFileNode ReadOnlyEntry(string text, string folder = null, bool isOwn = false)
        {
            OptionsFileNode entry = Node(text, false);
            entry.IsReadOnly = true;
            entry.IsOpenCAD2D = isOwn;

            if (folder != null)
            {
                entry.Browse = OptionsFileBrowse.Open;
                entry.OpenPath = folder;
            }

            return entry;
        }

        private OptionsFileNode ListEntry(OptionsFileList kind, object row)
        {
            OptionsFileNode entry = Node(string.Empty, false);
            entry.List = kind;
            entry.Row = row;

            if (row is FontFolderRow folder)
            {
                entry.Read = () => folder.Folder;
                entry.Write = v => folder.Folder = v;
                entry.Placeholder = CadTexts.Get("ui.global-settings.empty-double-click-to-type-a");
                entry.Browse = OptionsFileBrowse.Folder;
            }
            else
            {
                var trusted = (TrustedFolderRow)row;
                entry.TextOf = () => trusted.Entry + trusted.ProgramMark + trusted.MissingMark;
                entry.IsReadOnly = trusted.IsProgramFolder;
            }

            return entry;
        }

        private IEnumerable<OptionsFileNode> ListEntries(OptionsFileList kind) =>
            kind == OptionsFileList.Trusted
                ? TrustedFolders.Select(r => ListEntry(kind, r))
                : FolderRows(kind).Select(r => ListEntry(kind, r));

        private ObservableCollection<FontFolderRow> FolderRows(OptionsFileList kind) =>
            kind == OptionsFileList.Support ? SupportFolders : FontFolders;

        private OptionsFileNode ListNode(string label, string help, OptionsFileList kind, bool isOwn = false)
        {
            OptionsFileNode group = Node(label, true, help, true);
            group.List = kind;
            group.IsOpenCAD2D = isOwn;
            return Under(group, ListEntries(kind).ToArray());
        }

        /// <summary>The working support file search path: the folders in use, yours and then the defaults, read-only.</summary>
        private OptionsFileNode WorkingNode()
        {
            OptionsFileNode group = Node(
                CadTexts.Get("ui.global-settings.working-support-file-search-path"),
                true,
                CadTexts.Get("ui.global-settings.the-folders-in-use-in-the")
            );
            IEnumerable<OptionsFileNode> entries = SupportFolders
                .Concat(FontFolders)
                .Where(r => r.Folder.Length > 0)
                .Select(r => ReadOnlyEntry(r.Folder, r.Folder))
                .Concat(
                    DefaultFontFolders
                        .Concat(DefaultSupportFolders)
                        .Select(r => ReadOnlyEntry(r.Kind + ": " + r.ToString(), r.Folder))
                );
            return Under(group, entries.ToArray());
        }

        private void RefreshWorking()
        {
            int at = FileNodes.IndexOf(FileNodes.FirstOrDefault(n => n.Label == "Working Support File Search Path"));

            if (at >= 0)
            {
                OptionsFileNode old = FileNodes[at];
                OptionsFileNode fresh = WorkingNode();
                fresh.IsExpanded = old.IsExpanded;
                FileNodes[at] = fresh;
            }
        }

        /// <summary>Makes the tree again over the settings being edited, in the order of AutoCAD 2021's Files tab.</summary>
        private void BuildFilesTree()
        {
            _fileSelected = null;
            FileNodes.Clear();
            GlobalSettingRow alternateFont = Row(
                CadTexts.Get("ui.global-settings.text-and-fonts"),
                CadTexts.Get("ui.global-settings.replacement-font-fontalt")
            );
            GlobalSettingRow fontMap = Row(
                CadTexts.Get("ui.global-settings.text-and-fonts"),
                CadTexts.Get("ui.global-settings.font-mapping-file-fontmap")
            );
            GlobalSettingRow plotStyles = Row(
                CadTexts.Get("ui.global-settings.save-and-export"),
                CadTexts.Get("ui.global-settings.plot-style-tables-folder")
            );
            GlobalSettingRow templates = Row(
                CadTexts.Get("ui.global-settings.save-and-export"),
                CadTexts.Get("ui.global-settings.template-folder-templatepath")
            );
            GlobalSettingRow qnew = Row(
                CadTexts.Get("ui.global-settings.save-and-export"),
                CadTexts.Get("ui.global-settings.default-template-for-qnew")
            );
            GlobalSettingRow saveFolder = Row(
                CadTexts.Get("ui.global-settings.save-and-export"),
                CadTexts.Get("ui.global-settings.save-folder")
            );
            GlobalSettingRow autosave = Row(
                CadTexts.Get("ui.global-settings.files"),
                CadTexts.Get("ui.global-settings.automatic-save-file-location-2")
            );
            string documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            string sheetSets = string.IsNullOrEmpty(_working.SheetSetStoreFolder)
                ? Path.Combine(documents, "OpenCAD2D Sheet Sets")
                : _working.SheetSetStoreFolder;
            string temporary = Path.GetTempPath().TrimEnd('\\');
            string plotStyleFolder = CadPlotStyleFolder.Resolve(string.Empty, _model.SettingsPath);
            string pluginsFolder = _roots.FolderOf(CadSupportKind.Plugins);

            FileNodes.Add(
                ListNode(
                    CadTexts.Get("ui.global-settings.support-file-search-path"),
                    CadTexts.Join(HatchOrderText, " ", LinetypeOrderText),
                    OptionsFileList.Support
                )
            );
            FileNodes.Add(
                ListNode(
                    CadTexts.Get("ui.global-settings.font-file-search-path"),
                    FontOrderText,
                    OptionsFileList.Font,
                    true
                )
            );
            FileNodes.Add(WorkingNode());
            FileNodes.Add(
                ListNode(
                    CadTexts.Get("ui.global-settings.trusted-locations"),
                    CadTexts.Get("ui.global-settings.the-folders-autolisp-and-python-code"),
                    OptionsFileList.Trusted
                )
            );
            FileNodes.Add(Grey(CadTexts.Get("ui.global-settings.device-driver-file-search-path")));
            FileNodes.Add(Grey(CadTexts.Get("ui.global-settings.project-files-search-path")));
            FileNodes.Add(Grey(CadTexts.Get("ui.global-settings.customization-files")));
            FileNodes.Add(Grey(CadTexts.Get("ui.global-settings.help-and-miscellaneous-file-names")));

            OptionsFileNode lastResort = Node(CadTexts.Get("ui.global-settings.last-resort-font"), false);
            lastResort.IsReadOnly = true;
            lastResort.IsOpenCAD2D = true;
            lastResort.TextOf = () =>
                CadTexts.Format("ui.global-settings.last-resort-font-read-only", _working.DrawingFont);
            lastResort.HelpOf = () => CadTexts.Get("ui.global-settings.the-font-text-is-drawn-in");
            FileNodes.Add(
                Under(
                    Node(
                        CadTexts.Get("ui.global-settings.text-editor-dictionary-and-font-file"),
                        true,
                        CadTexts.Get("ui.global-settings.the-fonts-used-where-a-text"),
                        true
                    ),
                    Grey(CadTexts.Get("ui.global-settings.text-editor-application")),
                    Grey(CadTexts.Get("ui.global-settings.main-dictionary")),
                    Grey(CadTexts.Get("ui.global-settings.custom-dictionary-files")),
                    RowNode(
                        CadTexts.Get("ui.global-settings.alternate-font-file"),
                        CadTexts.Get("ui.global-settings.fontalt-the-font-text-is-drawn"),
                        alternateFont,
                        CadTexts.Get("ui.global-settings.none-2"),
                        OptionsFileBrowse.FontFile,
                        CadTexts.Get("ui.global-settings.fonts-shx-ttf-ttc-otf-shx"),
                        true
                    ),
                    lastResort,
                    RowNode(
                        CadTexts.Get("ui.global-settings.font-mapping-file"),
                        CadTexts.Get("ui.global-settings.fontmap-a-file-that-maps-fonts"),
                        fontMap,
                        CadTexts.Get("ui.global-settings.none-2"),
                        OptionsFileBrowse.File,
                        CadTexts.Get("ui.global-settings.font-mapping-files-fmp-fmp-all")
                    )
                )
            );
            FileNodes.Add(Grey(CadTexts.Get("ui.global-settings.print-file-spooler-and-prolog-section")));
            FileNodes.Add(
                Under(
                    Node(
                        CadTexts.Get("ui.global-settings.printer-support-file-path"),
                        true,
                        CadTexts.Get("ui.global-settings.the-folders-plot-devices-their-descriptions"),
                        true
                    ),
                    Grey(CadTexts.Get("ui.global-settings.printer-configuration-search-path")),
                    Grey(CadTexts.Get("ui.global-settings.printer-description-file-search-path")),
                    RowNode(
                        CadTexts.Get("ui.global-settings.plot-style-table-search-path"),
                        CadTexts.Format("ui.global-settings.the-folder-plot-style-tables-ctb", plotStyleFolder),
                        plotStyles,
                        CadTexts.Format("ui.global-settings.default", plotStyleFolder),
                        OptionsFileBrowse.Folder
                    )
                )
            );
            FileNodes.Add(
                RowNode(
                    CadTexts.Get("ui.global-settings.automatic-save-file-location"),
                    CadTexts.Format(
                        "ui.global-settings.savefilepath-the-folder-autosave-writes-copies",
                        GlobalSettings.DefaultAutosaveFolder
                    ),
                    autosave,
                    CadTexts.Format("ui.global-settings.default", GlobalSettings.DefaultAutosaveFolder),
                    OptionsFileBrowse.Folder
                )
            );
            FileNodes.Add(Grey(CadTexts.Get("ui.global-settings.color-book-locations")));
            FileNodes.Add(Grey(CadTexts.Get("ui.global-settings.data-sources-location")));
            FileNodes.Add(
                Under(
                    Node(
                        CadTexts.Get("ui.global-settings.template-settings"),
                        true,
                        CadTexts.Get("ui.global-settings.where-templates-are-kept-and-the"),
                        true
                    ),
                    RowNode(
                        CadTexts.Get("ui.global-settings.drawing-template-file-location"),
                        CadTexts.Format(
                            "ui.global-settings.templatepath-the-folder-news-select-template",
                            GlobalSettings.DefaultTemplateFolder
                        ),
                        templates,
                        CadTexts.Format("ui.global-settings.default", GlobalSettings.DefaultTemplateFolder),
                        OptionsFileBrowse.Folder
                    ),
                    Under(
                        Node(
                            CadTexts.Get("ui.global-settings.sheet-set-template-file-location"),
                            true,
                            CadTexts.Get("ui.global-settings.the-folder-the-new-sheet-set")
                        ),
                        ReadOnlyEntry(sheetSets, sheetSets)
                    ),
                    RowNode(
                        CadTexts.Get("ui.global-settings.default-template-file-name-for-qnew"),
                        CadTexts.Get("ui.global-settings.the-template-qnew-starts-a-new"),
                        qnew,
                        CadTexts.Get("ui.global-settings.none-the-built-in-metric-template"),
                        OptionsFileBrowse.File,
                        CadTexts.Get("ui.global-settings.drawing-templates-dwt-dwg-dxf-dwt")
                    ),
                    Grey(CadTexts.Get("ui.global-settings.default-template-for-sheet-creation-and"))
                )
            );
            FileNodes.Add(Grey(CadTexts.Get("ui.global-settings.tool-palettes-file-locations")));
            FileNodes.Add(Grey(CadTexts.Get("ui.global-settings.authoring-palette-file-locations")));
            FileNodes.Add(Grey(CadTexts.Get("ui.global-settings.log-file-location")));
            FileNodes.Add(Grey(CadTexts.Get("ui.global-settings.action-recorder-settings")));
            FileNodes.Add(Grey(CadTexts.Get("ui.global-settings.plot-and-publish-log-file-location")));
            FileNodes.Add(
                Under(
                    Node(
                        CadTexts.Get("ui.global-settings.temporary-drawing-file-location"),
                        true,
                        CadTexts.Get("ui.global-settings.where-temporary-files-are-made-the")
                    ),
                    ReadOnlyEntry(temporary, temporary)
                )
            );
            FileNodes.Add(Grey(CadTexts.Get("ui.global-settings.temporary-external-reference-file-location")));
            FileNodes.Add(Grey(CadTexts.Get("ui.global-settings.texture-maps-search-path")));
            FileNodes.Add(Grey(CadTexts.Get("ui.global-settings.i-drop-associated-file-location")));
            FileNodes.Add(Grey(CadTexts.Get("ui.global-settings.dgn-mapping-setups-location")));
            FileNodes.Add(
                RowNode(
                    CadTexts.Get("ui.global-settings.drawing-save-location"),
                    CadTexts.Format("ui.global-settings.the-folder-drawings-are-saved-and", documents),
                    saveFolder,
                    CadTexts.Format("ui.global-settings.default", documents),
                    OptionsFileBrowse.Folder
                )
            );
            FileNodes[FileNodes.Count - 1].IsOpenCAD2D = true;

            if (IsPythonUsed)
            {
                OptionsFileNode executable = ValueNode(
                    CadTexts.Get("ui.global-settings.python-executable"),
                    CadTexts.Get("ui.global-settings.the-cpython-3-11-to-3"),
                    () => PythonPath ?? string.Empty,
                    v => PythonPath = v,
                    CadTexts.Get("ui.global-settings.automatic"),
                    OptionsFileBrowse.Python,
                    null,
                    false,
                    true
                );
                executable.HelpOf = () =>
                {
                    string help = CadTexts.Format(
                        "ui.global-settings.the-python-each-python-tool-found",
                        PythonFound,
                        PythonSource
                    );
                    string passedOver = HasPythonPassedOver
                        ? CadTexts.Format(
                            "ui.global-settings.passed-over",
                            PythonPassedOver.Aggregate((a, b) => CadTexts.Join(a, "; ", b))
                        )
                        : string.Empty;
                    string started = HasPythonStarted
                        ? CadTexts.Get("ui.global-settings.a-python-tool-is-running")
                        : string.Empty;
                    return CadTexts.Join(help, passedOver, started);
                };
                OptionsFileNode suite = Node(
                    CadTexts.Get("ui.global-settings.python-startup-suite-read-only"),
                    true,
                    CadTexts.Get("ui.global-settings.the-python-tools-loaded-at-every")
                );
                OptionsFileNode[] suiteEntries =
                    _working.PythonStartupSuite.Count == 0
                        ? new[] { ReadOnlyEntry(CadTexts.Get("ui.global-settings.none")) }
                        : _working.PythonStartupSuite.Select(f => ReadOnlyEntry(f)).ToArray();
                DefaultFolderRow pythons = DefaultPythonFolders.FirstOrDefault();
                OptionsFileNode pythonsFolder = Node(
                    CadTexts.Get("ui.global-settings.pythons-folder-read-only"),
                    true,
                    CadTexts.Get("ui.global-settings.the-pythons-folder-beside-opencad2d-core")
                );
                OptionsFileNode python = Under(
                    Node(
                        CadTexts.Get("ui.global-settings.python"),
                        true,
                        CadTexts.Get("ui.global-settings.where-the-python-tools-run"),
                        true
                    ),
                    executable,
                    Under(suite, suiteEntries),
                    pythons == null
                        ? pythonsFolder
                        : Under(pythonsFolder, ReadOnlyEntry(pythons.ToString(), pythons.Folder))
                );
                python.IsOpenCAD2D = true;
                FileNodes.Add(python);
            }

            OptionsFileNode plugins = Under(
                Node(
                    CadTexts.Get("ui.global-settings.plugins-folder-read-only"),
                    true,
                    CadTexts.Get("ui.global-settings.the-plugins-folder-beside-the-exe")
                ),
                ReadOnlyEntry(pluginsFolder ?? CadTexts.Get("ui.global-settings.not-found"), pluginsFolder)
            );
            plugins.IsOpenCAD2D = true;
            FileNodes.Add(plugins);

            OptionsFileNode first = FileNodes[0];
            first.IsSelected = true;
            RaiseFileCommands();
        }

        /// <summary>Makes the children of a list's node again from its folders, and selects the entry of <paramref name="select"/> (the node itself where none).</summary>
        private void RefreshFileList(OptionsFileList kind, object select)
        {
            OptionsFileNode group = FileNodes.FirstOrDefault(n => n.IsGroup && n.List == kind);

            if (group == null)
            {
                return;
            }

            bool hadSelection = _fileSelected != null && (_fileSelected == group || _fileSelected.Parent == group);
            group.Children.Clear();

            foreach (OptionsFileNode entry in ListEntries(kind))
            {
                entry.Parent = group;
                group.Children.Add(entry);
            }

            RefreshWorking();

            if (select != null)
            {
                group.IsExpanded = true;
                (group.Children.FirstOrDefault(c => c.Row == select) ?? group).IsSelected = true;
            }
            else if (hadSelection)
            {
                group.IsSelected = true;
            }

            RaiseFileCommands();
        }

        /// <summary>A list of folders changed, by the tree or by a command: its node shows the folders again, the node selected kept where it is still there.</summary>
        private void OnFolderListChanged(OptionsFileList kind)
        {
            if (!_loading && FileNodes.Count > 0)
            {
                RefreshFileList(kind, _fileSelected?.List == kind ? _fileSelected.Row : null);
            }
        }

        private bool CanBrowseNode(OptionsFileNode node) =>
            node != null
            && !node.IsDisabled
            && node.Browse != OptionsFileBrowse.None
            && (
                node.Browse != OptionsFileBrowse.Open
                || (CadShareProbe.Shared.Answers(node.OpenPath) && Directory.Exists(node.OpenPath))
            );

        private void BrowseNode(OptionsFileNode node)
        {
            if (!CanBrowseNode(node))
            {
                return;
            }

            string picked;

            switch (node.Browse)
            {
                case OptionsFileBrowse.Open:
                    OpenFolder?.Invoke(node.OpenPath);
                    return;
                case OptionsFileBrowse.Python:
                    BrowsePythonCommand.Execute(null);
                    node.Refresh();
                    RaiseFileCommands();
                    return;
                case OptionsFileBrowse.Folder:
                    picked = BrowseFolder?.Invoke();
                    break;
                case OptionsFileBrowse.FontFile:
                    picked = BrowseFile?.Invoke(node.BrowseFilter);
                    picked = string.IsNullOrWhiteSpace(picked) ? null : CadTrueTypeFonts.SafeFileName(picked) ?? picked;
                    break;
                default:
                    picked = BrowseFile?.Invoke(node.BrowseFilter);
                    break;
            }

            if (!string.IsNullOrWhiteSpace(picked))
            {
                SetNodeValue(node, picked);
            }
        }

        /// <summary>Gives an entry the value typed or chosen, and shows it again where it matters: the working path, the buttons.</summary>
        private void SetNodeValue(OptionsFileNode node, string value)
        {
            if (!node.IsEditable)
            {
                return;
            }

            node.Write(value);
            node.Refresh();

            if (node.List == OptionsFileList.Support || node.List == OptionsFileList.Font)
            {
                RefreshWorking();
            }

            RaiseFileCommands();
        }

        private void AddToList(OptionsFileNode node)
        {
            switch (node?.List)
            {
                case OptionsFileList.Support:
                case OptionsFileList.Font:
                    string picked = BrowseFolder?.Invoke();

                    if (!string.IsNullOrWhiteSpace(picked))
                    {
                        ObservableCollection<FontFolderRow> rows = FolderRows(node.List);
                        (node.List == OptionsFileList.Support ? AddSupportFolderCommand : AddFontFolderCommand).Execute(
                            picked
                        );
                        RefreshFileList(node.List, rows[rows.Count - 1]);
                    }

                    break;
                case OptionsFileList.Trusted:
                    int before = TrustedFolders.Count;
                    AddTrustedFolderCommand.Execute(null);
                    RefreshFileList(
                        OptionsFileList.Trusted,
                        TrustedFolders.Count > before ? SelectedTrustedFolder : null
                    );
                    break;
            }
        }

        private bool CanRemoveNode(OptionsFileNode node)
        {
            if (node == null || node.IsDisabled)
            {
                return false;
            }

            if (node.Row != null)
            {
                return !(node.Row is TrustedFolderRow trusted && trusted.IsProgramFolder);
            }

            return node.IsEditable && node.HasValue;
        }

        private void RemoveNode(OptionsFileNode node)
        {
            if (!CanRemoveNode(node))
            {
                return;
            }

            if (node.Row is FontFolderRow folder)
            {
                ObservableCollection<FontFolderRow> rows = FolderRows(node.List);
                int index = rows.IndexOf(folder);
                rows.Remove(folder);
                RefreshFileList(node.List, rows.Count == 0 ? null : rows[Math.Min(index, rows.Count - 1)]);
            }
            else if (node.Row is TrustedFolderRow trusted)
            {
                SelectedTrustedFolder = trusted;
                RemoveTrustedFolderCommand.Execute(null);
                RefreshFileList(OptionsFileList.Trusted, SelectedTrustedFolder);
            }
            else
            {
                SetNodeValue(node, string.Empty);
            }
        }

        private bool CanMoveNode(OptionsFileNode node, int step)
        {
            if (node?.Row == null || node.IsDisabled)
            {
                return false;
            }

            if (node.Row is TrustedFolderRow trusted)
            {
                int at = TrustedFolders.IndexOf(trusted);
                return !trusted.IsProgramFolder && at + step >= 1 && at + step < TrustedFolders.Count;
            }

            int index = FolderRows(node.List).IndexOf((FontFolderRow)node.Row);
            return index >= 0 && index + step >= 0 && index + step < FolderRows(node.List).Count;
        }

        private void MoveNode(OptionsFileNode node, int step)
        {
            if (!CanMoveNode(node, step))
            {
                return;
            }

            if (node.Row is TrustedFolderRow trusted)
            {
                SelectedTrustedFolder = trusted;
                ((DelegateCommand)(step < 0 ? MoveTrustedFolderUpCommand : MoveTrustedFolderDownCommand)).Execute(null);
            }
            else
            {
                ObservableCollection<FontFolderRow> rows = FolderRows(node.List);
                int index = rows.IndexOf((FontFolderRow)node.Row);
                rows.Move(index, index + step);
            }

            RefreshFileList(node.List, node.Row);
        }
    }
}
