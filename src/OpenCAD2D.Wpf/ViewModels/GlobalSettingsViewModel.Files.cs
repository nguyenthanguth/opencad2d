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
        internal const string NotAvailable = "Not available in OpenCAD2D yet.";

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
                entry.Placeholder = "(empty: double-click to type a folder)";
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
                "Working Support File Search Path",
                true,
                "The folders in use, in the order they are searched: those you list under Support File Search Path and Font File Search Path, then the default folders beside OpenCAD2D.Core.dll. Read-only; Browse... opens the selected folder in Explorer."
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
            GlobalSettingRow alternateFont = Row("Text and fonts", "Replacement font (FONTALT)");
            GlobalSettingRow fontMap = Row("Text and fonts", "Font mapping file (FONTMAP)");
            GlobalSettingRow plotStyles = Row("Save and export", "Plot style tables folder");
            GlobalSettingRow templates = Row("Save and export", "Template folder (TEMPLATEPATH)");
            GlobalSettingRow qnew = Row("Save and export", "Default template for QNEW");
            GlobalSettingRow saveFolder = Row("Save and export", "Save folder");
            GlobalSettingRow autosave = Row("Files", "Automatic save file location");
            string documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            string sheetSets = string.IsNullOrEmpty(_working.SheetSetStoreFolder)
                ? Path.Combine(documents, "OpenCAD2D Sheet Sets")
                : _working.SheetSetStoreFolder;
            string temporary = Path.GetTempPath().TrimEnd('\\');
            string plotStyleFolder = CadPlotStyleFolder.Resolve(string.Empty, _model.SettingsPath);
            string pluginsFolder = _roots.FolderOf(CadSupportKind.Plugins);

            FileNodes.Add(
                ListNode("Support File Search Path", HatchOrderText + " " + LinetypeOrderText, OptionsFileList.Support)
            );
            FileNodes.Add(ListNode("Font File Search Path", FontOrderText, OptionsFileList.Font, true));
            FileNodes.Add(WorkingNode());
            FileNodes.Add(
                ListNode(
                    "Trusted Locations",
                    "The folders AutoLISP and Python code may be loaded from (TRUSTEDPATHS); the folder of the program is always trusted. A \\... at the end of an entry trusts the folders under it too. A folder the app can write in asks first. Security Options, on the System tab, shows the same list.",
                    OptionsFileList.Trusted
                )
            );
            FileNodes.Add(Grey("Device Driver File Search Path"));
            FileNodes.Add(Grey("Project Files Search Path"));
            FileNodes.Add(Grey("Customization Files"));
            FileNodes.Add(Grey("Help and Miscellaneous File Names"));

            OptionsFileNode lastResort = Node("Last resort font", false);
            lastResort.IsReadOnly = true;
            lastResort.IsOpenCAD2D = true;
            lastResort.TextOf = () => "Last resort font (read-only): " + _working.DrawingFont;
            lastResort.HelpOf = () =>
                "The font text is drawn in where its font is not found and the alternate font is not found either. Read-only here.";
            FileNodes.Add(
                Under(
                    Node(
                        "Text Editor, Dictionary, and Font File Names",
                        true,
                        "The fonts used where a text style's font is missing, and the file that maps fonts to others.",
                        true
                    ),
                    Grey("Text Editor Application"),
                    Grey("Main Dictionary"),
                    Grey("Custom Dictionary Files"),
                    RowNode(
                        "Alternate Font File",
                        "FONTALT: the font text is drawn in where its font is not found. Browse... takes the name of a font file; a font family installed in Windows can be typed. A font not found is drawn in OpenCAD2D ISO (opencad2d), the single-stroke font of the app, by default.",
                        alternateFont,
                        "(none)",
                        OptionsFileBrowse.FontFile,
                        "Fonts (*.shx;*.ttf;*.ttc;*.otf)|*.shx;*.ttf;*.ttc;*.otf|All files (*.*)|*.*",
                        true
                    ),
                    lastResort,
                    RowNode(
                        "Font Mapping File",
                        "FONTMAP: a file that maps fonts to others, one pair to a line (Arial;simplex.shx). Empty for none.",
                        fontMap,
                        "(none)",
                        OptionsFileBrowse.File,
                        "Font mapping files (*.fmp)|*.fmp|All files (*.*)|*.*"
                    )
                )
            );
            FileNodes.Add(Grey("Print File, Spooler, and Prolog Section Names"));
            FileNodes.Add(
                Under(
                    Node(
                        "Printer Support File Path",
                        true,
                        "The folders plot devices, their descriptions and plot style tables are looked for in.",
                        true
                    ),
                    Grey("Printer Configuration Search Path"),
                    Grey("Printer Description File Search Path"),
                    RowNode(
                        "Plot Style Table Search Path",
                        "The folder plot style tables (.ctb and .stb) are kept in. Empty: the default folder, "
                            + plotStyleFolder
                            + ", which holds the built-in tables.",
                        plotStyles,
                        "(default) " + plotStyleFolder,
                        OptionsFileBrowse.Folder
                    )
                )
            );
            FileNodes.Add(
                RowNode(
                    "Automatic Save File Location",
                    "SAVEFILEPATH: the folder autosave writes copies of untitled drawings to. Empty: "
                        + GlobalSettings.DefaultAutosaveFolder
                        + ". A drawing with a file is saved aside beside it.",
                    autosave,
                    "(default) " + GlobalSettings.DefaultAutosaveFolder,
                    OptionsFileBrowse.Folder
                )
            );
            FileNodes.Add(Grey("Color Book Locations"));
            FileNodes.Add(Grey("Data Sources Location"));
            FileNodes.Add(
                Under(
                    Node(
                        "Template Settings",
                        true,
                        "Where templates are kept and the template QNEW starts a new drawing from.",
                        true
                    ),
                    RowNode(
                        "Drawing Template File Location",
                        "TEMPLATEPATH: the folder NEW's Select Template starts in. Empty: the DrawingTemplates folder beside OpenCAD2D.Core.dll ("
                            + GlobalSettings.DefaultTemplateFolder
                            + ").",
                        templates,
                        "(default) " + GlobalSettings.DefaultTemplateFolder,
                        OptionsFileBrowse.Folder
                    ),
                    Under(
                        Node(
                            "Sheet Set Template File Location",
                            true,
                            "The folder the new sheet set wizard offers for the .dst file. Read-only here; NEWSHEETSET changes it."
                        ),
                        ReadOnlyEntry(sheetSets, sheetSets)
                    ),
                    RowNode(
                        "Default Template File Name for QNEW",
                        "The template QNEW starts a new drawing from: a .dwt, .dwg or .dxf, with its folder or in the template folder. Empty: the built-in metric template.",
                        qnew,
                        "(none: the built-in metric template)",
                        OptionsFileBrowse.File,
                        "Drawing templates (*.dwt;*.dwg;*.dxf)|*.dwt;*.dwg;*.dxf|All files (*.*)|*.*"
                    ),
                    Grey("Default Template for Sheet Creation and Page Setup Overrides")
                )
            );
            FileNodes.Add(Grey("Tool Palettes File Locations"));
            FileNodes.Add(Grey("Authoring Palette File Locations"));
            FileNodes.Add(Grey("Log File Location"));
            FileNodes.Add(Grey("Action Recorder Settings"));
            FileNodes.Add(Grey("Plot and Publish Log File Location"));
            FileNodes.Add(
                Under(
                    Node(
                        "Temporary Drawing File Location",
                        true,
                        "Where temporary files are made: the Windows temp folder. Read-only here."
                    ),
                    ReadOnlyEntry(temporary, temporary)
                )
            );
            FileNodes.Add(Grey("Temporary External Reference File Location"));
            FileNodes.Add(Grey("Texture Maps Search Path"));
            FileNodes.Add(Grey("i-drop Associated File Location"));
            FileNodes.Add(Grey("DGN Mapping Setups Location"));
            FileNodes.Add(
                RowNode(
                    "Drawing Save Location",
                    "The folder drawings are saved and exported to. Empty: your Documents folder (" + documents + ").",
                    saveFolder,
                    "(default) " + documents,
                    OptionsFileBrowse.Folder
                )
            );
            FileNodes[FileNodes.Count - 1].IsOpenCAD2D = true;

            if (IsPythonUsed)
            {
                OptionsFileNode executable = ValueNode(
                    "Python Executable",
                    "The CPython 3.11 to 3.15 (64-bit) that each Python tool and PYRUN make their own environment from: a python.exe or its folder. Empty: found automatically (the Python launcher's registry, newest first, else the Python the setup carries). Each tool has its own packages in an environment of its own, never those of this Python.",
                    () => PythonPath ?? string.Empty,
                    v => PythonPath = v,
                    "(automatic)",
                    OptionsFileBrowse.Python,
                    null,
                    false,
                    true
                );
                executable.HelpOf = () =>
                    "The Python each Python tool and PYRUN make their own environment from: CPython 3.11 to 3.15, 64-bit. Empty: found automatically. Found: "
                    + PythonFound
                    + " ("
                    + PythonSource
                    + ")."
                    + (
                        HasPythonPassedOver
                            ? " Passed over: " + string.Join("; ", PythonPassedOver) + "."
                            : string.Empty
                    )
                    + (
                        HasPythonStarted
                            ? " A Python tool is running in this session: a change takes effect when its process starts again (unload the tool, or restart the app)."
                            : string.Empty
                    );
                OptionsFileNode suite = Node(
                    "Python Startup Suite (read-only)",
                    true,
                    "The Python tools loaded at every start, in the order they load. Read-only: tick At start of a tool in Load/Unload Applications (APPLOAD) to change it."
                );
                OptionsFileNode[] suiteEntries =
                    _working.PythonStartupSuite.Count == 0
                        ? new[] { ReadOnlyEntry("None") }
                        : _working.PythonStartupSuite.Select(f => ReadOnlyEntry(f)).ToArray();
                DefaultFolderRow pythons = DefaultPythonFolders.FirstOrDefault();
                OptionsFileNode pythonsFolder = Node(
                    "Pythons folder (read-only)",
                    true,
                    "The Pythons folder beside OpenCAD2D.Core.dll: each folder in it that holds a requirements.txt is a Python tool loaded once at start. Read-only; Browse... opens it in Explorer."
                );
                OptionsFileNode python = Under(
                    Node("Python", true, "Where the Python tools run.", true),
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
                    "Plugins folder (read-only)",
                    true,
                    "The Plugins folder beside the exe: every .dll in it, and every folder of .dll files, is loaded as a plugin at every start. Read-only; Browse... opens it in Explorer."
                ),
                ReadOnlyEntry(pluginsFolder ?? "(not found)", pluginsFolder)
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
