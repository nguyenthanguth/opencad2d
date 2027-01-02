using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;
using System.Windows.Media;
using GeometryHelper.Dxf;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The Block Editor of the window (BEDIT): the Edit Block Definition dialog, the green Block Editor tab while a block is
    /// open, the one Model tab, and the question BCLOSE asks of a block with changes not saved.
    /// </summary>
    public sealed partial class MainViewModel
    {
        private CadBlockEditorTab _blockEditorTab;
        private CadBlockEditor _shownEditor;
        private CadDocument _shownEditorDocument;
        private bool _authoringPaletteOpen;

        /// <summary>
        /// Gets or sets how the workspace shows the Edit Block Definition dialog, and the same window titled Save Block As; the
        /// block chosen and the action it closed with are in its request. With none set, BEDIT and BSAVEAS ask on the command line.
        /// </summary>
        public Func<BlockEditViewModel, bool> ShowBlockEdit { get; set; }

        /// <summary>
        /// Gets or sets how the workspace asks BCLOSE's question of a block with changes not saved, "Save changes to
        /// DOOR_900?", the name given: Save, Discard, or null for Cancel. With none set, BCLOSE asks on the command line.
        /// </summary>
        public Func<string, string> AskSaveBlockChanges { get; set; }

        /// <summary>Gets the contextual Block Editor tab, shown, green, while a block is open in the Block Editor.</summary>
        public CadWorkspaceExtension BlockEditorTab
        {
            get
            {
                if (_blockEditorTab == null)
                {
                    _blockEditorTab = new CadBlockEditorTab();
                    _builtInTabs.Add(_blockEditorTab);
                }

                return _blockEditorTab;
            }
        }

        /// <summary>Gets whether the drawing shown has a block open in the Block Editor.</summary>
        public bool IsBlockEditing => _current?.Document.BlockEditor != null;

        /// <summary>Gets whether the + after the tabs that adds a layout shows: with a drawing, outside the Block Editor, where the layout tabs are hidden.</summary>
        public bool CanAddLayout => HasDocument && !IsBlockEditing;

        /// <summary>The state text of the status bar in the Block Editor: "Unsaved changes to DOOR_900", or "Block Editor: DOOR_900"; null outside it.</summary>
        private string BlockEditorStatus
        {
            get
            {
                CadBlockEditor editor = _current?.Document.BlockEditor;
                return editor == null ? null
                    : editor.HasUnsavedChanges ? CadTexts.Format("ui.main.unsaved-changes-to", editor.Name)
                    : CadTexts.Format("ui.main.block-editor-of", editor.Name);
            }
        }

        /// <summary>The spaces given a tab: the Block Editor's alone while it is open, as AutoCAD hides the layout tabs; else every space.</summary>
        private static IReadOnlyList<CadSpace> TabSpaces(CadDocument document) =>
            document.BlockEditor != null ? new[] { document.CurrentSpace } : document.Spaces;

        /// <summary>
        /// Takes every dialog the window hooked off the view model, as the screenshot mode needs, where nothing may open a real
        /// window: each Show*, Ask*, Pick* and Confirm* function set to null, so that its command asks on the command line or
        /// does nothing, and the handlers of every *Requested event (Save As, Open, Global settings, the Layer manager) let go.
        /// </summary>
        internal void StubDialogs()
        {
            const System.Reflection.BindingFlags Instance =
                System.Reflection.BindingFlags.Instance
                | System.Reflection.BindingFlags.Public
                | System.Reflection.BindingFlags.NonPublic;

            foreach (
                System.Reflection.PropertyInfo property in typeof(MainViewModel)
                    .GetProperties(Instance)
                    .OrderBy(p => p.Name, StringComparer.Ordinal)
            )
            {
                bool hook =
                    property.Name.StartsWith("Show", StringComparison.Ordinal)
                    || property.Name.StartsWith("Ask", StringComparison.Ordinal)
                    || property.Name.StartsWith("Pick", StringComparison.Ordinal)
                    || property.Name.StartsWith("Confirm", StringComparison.Ordinal);

                if (
                    hook
                    && typeof(Delegate).IsAssignableFrom(property.PropertyType)
                    && property.CanWrite
                    && property.GetSetMethod(true) != null
                )
                {
                    property.SetValue(this, null);
                }
            }

            foreach (
                System.Reflection.FieldInfo field in typeof(MainViewModel)
                    .GetFields(Instance)
                    .OrderBy(f => f.Name, StringComparer.Ordinal)
            )
            {
                if (
                    typeof(Delegate).IsAssignableFrom(field.FieldType)
                    && field.Name.IndexOf("Requested", StringComparison.Ordinal) >= 0
                )
                {
                    field.SetValue(this, null);
                }
            }
        }

        /// <summary>Block Properties: the selection let go, so that Properties shows the Block group of the block open.</summary>
        internal void ShowBlockProperties()
        {
            ClearSelection();
            IsPropertiesPanelShown = true;
            PropertiesRequested?.Invoke(this, EventArgs.Empty);
            UpdateProperties();
        }

        /// <summary>Edit Block: the block open closed (asked about its changes), then the Edit Block Definition dialog, as AutoCAD's button.</summary>
        internal void EditAnotherBlock()
        {
            StartCommand("BCLOSE");

            if (_current != null && _current.Document.BlockEditor == null && !_current.Session.IsRunning)
            {
                StartCommand("BEDIT");
            }
        }

        /// <summary>A request of the Block Editor's commands: the dialog or the question shown where the workspace shows it.</summary>
        private void OnBlockEditorRequested(CadUiRequestEventArgs e)
        {
            switch (e.Payload)
            {
                case CadBlockEditRequest edit when ShowBlockEdit != null:
                    e.Handled = ShowBlockEdit(new BlockEditViewModel(edit));
                    break;
                case string name when e.Name == "BCLOSE" && AskSaveBlockChanges != null:
                    e.Answer = AskSaveBlockChanges(name);
                    e.Handled = true;
                    break;
                case CadVisibilityStatesRequest states when ShowVisibilityStates != null:
                    ShowVisibilityStates(new VisibilityStatesViewModel(states.Document));
                    e.Handled = true;
                    break;
                case CadAttributeOrderRequest order when ShowAttributeOrder != null:
                    ShowAttributeOrder(new AttributeOrderViewModel(order));
                    e.Handled = true;
                    break;
                case CadLookupTableRequest table when ShowLookupTable != null:
                    ShowLookupTable(new LookupTableViewModel(table));
                    e.Handled = true;
                    break;
                case CadBlockTableRequest blockTable when ShowBlockTable != null:
                    ShowBlockTable(new BlockTableViewModel(blockTable));
                    e.Handled = true;
                    break;
                case CadCycleOrderRequest cycle when ShowCycleOrder != null:
                    ShowCycleOrder(new CycleOrderViewModel(cycle));
                    e.Handled = true;
                    break;
                case CadAuthoringPaletteRequest palette when ShowAuthoringPalette != null:
                    _authoringPaletteOpen = palette.Show;
                    ShowAuthoringPalette(palette.Show ? new AuthoringPaletteViewModel(this) : null);
                    e.Handled = true;
                    break;
                case CadTestBlockRequest test:
                    // The block tried in a drawing of its own, listed among the open drawings under the title it is given.
                    OpenDocument(CadDocument.From(test.Database, FreeKey(test.Title)));
                    e.Handled = true;
                    break;
            }
        }

        /// <summary>
        /// Gets or sets how the workspace shows the Visibility States dialog of BVSTATE over the block open; with none set, BVSTATE
        /// asks on the command line (-BVSTATE).
        /// </summary>
        public Action<VisibilityStatesViewModel> ShowVisibilityStates { get; set; }

        /// <summary>
        /// Gets or sets how the workspace shows the Attribute Order dialog of BATTORDER; with none set, BATTORDER asks the tags on
        /// the command line.
        /// </summary>
        public Action<AttributeOrderViewModel> ShowAttributeOrder { get; set; }

        /// <summary>
        /// Gets or sets how the workspace shows the Property Lookup Table of BLOOKUPTABLE; with none set, its rows are typed on
        /// the command line.
        /// </summary>
        public Action<LookupTableViewModel> ShowLookupTable { get; set; }

        /// <summary>
        /// Gets or sets how the workspace shows the Block Properties Table of BTABLE; with none set, its rows are typed on the
        /// command line.
        /// </summary>
        public Action<BlockTableViewModel> ShowBlockTable { get; set; }

        /// <summary>
        /// Gets or sets how the workspace shows the Insertion Cycling Order dialog of BCYCLEORDER; with none set, the command asks
        /// the grips on the command line.
        /// </summary>
        public Action<CycleOrderViewModel> ShowCycleOrder { get; set; }

        /// <summary>
        /// Gets or sets how the workspace shows the Block Authoring Palettes (BAUTHORPALETTE) as a window of their own, or closes
        /// them, given null; with none set, the command says the window shows them.
        /// </summary>
        public Action<AuthoringPaletteViewModel> ShowAuthoringPalette { get; set; }

        /// <summary>Follows the Block Editor of the drawing shown: its tab shown and chosen when a block opens, hidden when it closes; the tabs under the canvas with it.</summary>
        private void SyncBlockEditor()
        {
            CadDocument document = _current?.Document;
            CadBlockEditor editor = document?.BlockEditor;
            bool closePalette = false;

            if (!ReferenceEquals(editor, _shownEditor))
            {
                closePalette =
                    _shownEditor != null && (document == null || ReferenceEquals(document, _shownEditorDocument));
                _shownEditor = editor;
                _shownEditorDocument = editor != null ? document : null;

                if (editor != null)
                {
                    ((CadBlockEditorTab)BlockEditorTab).Show(new BlockEditorRibbonViewModel(this, editor));
                    SelectedTab = BlockEditorTab;
                }
                else if (_blockEditorTab != null && _blockEditorTab.IsTabVisible)
                {
                    _blockEditorTab.Hide();

                    if (SelectedTab == _blockEditorTab || SelectedTab == null)
                    {
                        SelectedTab = null;
                    }
                }

                Raise(nameof(IsBlockEditing));

                if (_current != null)
                {
                    SyncSpaceTabs();
                    RaiseSpace();
                }
            }

            // Close the Block Authoring Palettes on BCLOSE or when the last drawing closes (not on a tab switch).
            if (closePalette || (document == null && _authoringPaletteOpen))
            {
                _authoringPaletteOpen = false;
                ShowAuthoringPalette?.Invoke(null);
            }

            (_blockEditorTab?.TabContent as BlockEditorRibbonViewModel)?.Refresh();
            SyncLayoutTab();
            Raise(nameof(CanAddLayout));
            Raise(nameof(StatusText));
            Raise(nameof(ViewportLabel));
        }
    }

    /// <summary>The contextual Block Editor tab, green as a contextual tab, shown while a block is open in the Block Editor.</summary>
    internal sealed class CadBlockEditorTab : CadWorkspaceExtension
    {
        public override string TabHeader => CadTexts.Get("ui.main.block-editor");

        public void Show(BlockEditorRibbonViewModel ribbon)
        {
            TabContent = ribbon;
            IsTabVisible = true;
        }

        public void Hide()
        {
            IsTabVisible = false;
            TabContent = null;
        }
    }

    /// <summary>
    /// What the Block Editor tab does, as AutoCAD 2021's: Edit Block, Save Block, Save As; Attribute Definition and Block
    /// Properties; the Parameter and Action menus (BPARAMETER and BACTION with their kind answered); the visibility states of
    /// the block, live only where it has some; the Authoring Palettes, Test Block and Close Block Editor; Auto Constrain, Linear,
    /// Delete and the Parameter Manager, which start the constraint commands on the block's objects; Block Table (BTABLE) and
    /// Construction.
    /// </summary>
    public sealed class BlockEditorRibbonViewModel : ObservableObject
    {
        private readonly MainViewModel _model;
        private readonly CadBlockEditor _editor;

        internal BlockEditorRibbonViewModel(MainViewModel model, CadBlockEditor editor)
        {
            _model = model;
            _editor = editor;
            EditBlockCommand = new DelegateCommand(_ => model.EditAnotherBlock());
            SaveBlockCommand = new DelegateCommand(_ => model.StartCommand("BSAVE"));
            SaveAsCommand = new DelegateCommand(_ => model.StartCommand("BSAVEAS"));
            AttributeDefinitionCommand = new DelegateCommand(_ => model.StartCommand("ATTDEF"));
            BlockPropertiesCommand = new DelegateCommand(_ => model.ShowBlockProperties());
            CloseCommand = new DelegateCommand(_ => model.StartCommand("BCLOSE"));
            AuthoringPalettesCommand = new DelegateCommand(_ => model.StartCommand("BAUTHORPALETTE"));
            VisibilityStatesCommand = new DelegateCommand(_ => model.StartCommand("BVSTATE"));
            MakeVisibleCommand = new DelegateCommand(_ => model.StartCommand("BVSHOW"));
            MakeInvisibleCommand = new DelegateCommand(_ => model.StartCommand("BVHIDE"));
            ConstructionCommand = new DelegateCommand(_ => model.StartCommand("BCONSTRUCTION"));
            BlockTableCommand = new DelegateCommand(_ => model.StartCommand("BTABLE"));
            TestBlockCommand = new DelegateCommand(_ => model.StartCommand("BTESTBLOCK"));
            AutoConstrainCommand = new DelegateCommand(_ => model.StartCommand("AUTOCONSTRAIN"));
            LinearConstraintCommand = new DelegateCommand(_ => model.StartCommand("DCLINEAR"));
            DeleteConstraintsCommand = new DelegateCommand(_ => model.StartCommand("DELCONSTRAINT"));
            ParameterManagerCommand = new DelegateCommand(_ => model.StartCommand("PARAMETERS"));
        }

        private string _lastParameter = CadTexts.Get("ui.main.point");
        private string _lastAction = CadTexts.Get("ui.main.move");

        /// <summary>Gets the text of the Parameter button: the parameter last made, with its arrow.</summary>
        public string ParameterButton => CadTexts.Join(_lastParameter, " ▾");

        /// <summary>Gets the text of the Action button: the action last made, with its arrow.</summary>
        public string ActionButton => CadTexts.Join(_lastAction, " ▾");

        /// <summary>Gets the items of the menu the Parameter button opens, one for each kind of parameter; Lookup is greyed, as its table is not in this version.</summary>
        internal IReadOnlyList<CadMenuItemViewModel> ParameterItems
        {
            get
            {
                var items = new List<CadMenuItemViewModel>();

                foreach (string[] kind in BlockAuthoringKinds.Parameters)
                {
                    string label = kind[0];
                    string keyword = kind[1];
                    bool live = label != "Lookup";
                    items.Add(
                        new CadMenuItemViewModel(
                            label,
                            () =>
                            {
                                _lastParameter = label;
                                Raise(nameof(ParameterButton));
                                _model.StartCommandWithOption("BPARAMETER " + keyword);
                            },
                            live,
                            live ? "BPARAMETER " + keyword : BlockAuthoringKinds.NeedsTable
                        )
                    );
                }

                return items;
            }
        }

        /// <summary>Gets the items of the menu the Parameter Constraint button opens: the seven kinds and Convert.</summary>
        internal IReadOnlyList<CadMenuItemViewModel> ConstraintItems =>
            BlockAuthoringKinds
                .Constraints.Select(kind => new CadMenuItemViewModel(
                    kind[0],
                    () => _model.StartCommandWithOption("BCPARAMETER " + kind[1]),
                    true,
                    "BCPARAMETER " + kind[1]
                ))
                .ToList();

        /// <summary>Gets the items of the menu the Action button opens, one for each kind of action; Lookup is greyed, as its table is not in this version.</summary>
        internal IReadOnlyList<CadMenuItemViewModel> ActionItems
        {
            get
            {
                var items = new List<CadMenuItemViewModel>();

                foreach (string[] kind in BlockAuthoringKinds.Actions)
                {
                    string label = kind[0];
                    string keyword = kind[1];
                    bool live = label != "Lookup";
                    items.Add(
                        new CadMenuItemViewModel(
                            label,
                            () =>
                            {
                                _lastAction = label;
                                Raise(nameof(ActionButton));
                                _model.StartCommandWithOption("BACTION " + keyword);
                            },
                            live,
                            live ? "BACTION " + keyword : BlockAuthoringKinds.NeedsTable
                        )
                    );
                }

                return items;
            }
        }

        /// <summary>Gets the command of the Authoring Palettes button (BAUTHORPALETTE).</summary>
        public ICommand AuthoringPalettesCommand { get; }

        /// <summary>Gets the command of the Visibility States button (BVSTATE).</summary>
        public ICommand VisibilityStatesCommand { get; }

        /// <summary>Gets the command of Make Visible (BVSHOW).</summary>
        public ICommand MakeVisibleCommand { get; }

        /// <summary>Gets the command of Block Table (BTABLE).</summary>
        public ICommand BlockTableCommand { get; }

        /// <summary>Gets the command of Construction (BCONSTRUCTION).</summary>
        public ICommand ConstructionCommand { get; }

        /// <summary>Gets the command of Make Invisible (BVHIDE).</summary>
        public ICommand MakeInvisibleCommand { get; }

        /// <summary>Gets the command of Test Block (BTESTBLOCK).</summary>
        public ICommand TestBlockCommand { get; }

        /// <summary>Gets the command of Auto Constrain (AUTOCONSTRAIN) on the objects of the block.</summary>
        public ICommand AutoConstrainCommand { get; }

        /// <summary>Gets the command of Linear (DCLINEAR), the dimensional constraint of a distance in the block.</summary>
        public ICommand LinearConstraintCommand { get; }

        /// <summary>Gets the command of Delete (DELCONSTRAINT), which takes the constraints off the objects selected.</summary>
        public ICommand DeleteConstraintsCommand { get; }

        /// <summary>Gets the command of Parameter Manager (PARAMETERS), the palette of the block's constraint parameters.</summary>
        public ICommand ParameterManagerCommand { get; }

        /// <summary>Gets the name of the block open, or &lt;Current Drawing&gt;.</summary>
        public string Name => _editor.Name;

        /// <summary>Gets whether the block has changes not saved.</summary>
        public bool HasUnsavedChanges => _editor.HasUnsavedChanges;

        /// <summary>Gets whether the visibility state box is live: where the block open has visibility states; greyed where it has none.</summary>
        public bool HasVisibilityStates => _editor.VisibilityStates.Count > 0;

        /// <summary>Gets the states the visibility state box lists, in the block's order; "(none)" alone for a block of none.</summary>
        public IReadOnlyList<string> VisibilityStates =>
            HasVisibilityStates ? _editor.VisibilityStates : new[] { NoState };

        /// <summary>
        /// Gets or sets the state the box shows, and the editor with it: the entities another state lists and it does not are
        /// hidden, as AutoCAD's Block Editor hides them; "(none)" for a block of none. A state set is a view of the block, not
        /// an edit: no undo step, nothing to save.
        /// </summary>
        public string VisibilityState
        {
            get => _editor.VisibilityState ?? NoState;
            set
            {
                if (value == null || value == NoState || value == _editor.VisibilityState)
                {
                    return;
                }

                CadEditResult result = _model.Document?.SetBlockEditorVisibilityState(value)
                    ?? CadEditResult.Refuse(CadTexts.Get("ui.main.no-drawing-is-shown"));

                if (!result.Succeeded)
                {
                    _model.Say(result.Message);
                }

                Raise(nameof(VisibilityState));
            }
        }

        /// <summary>The text of the visibility state box of a block of no states.</summary>
        private static string NoState => CadTexts.Get("ui.main.none-2");

        /// <summary>Gets the command of Edit Block: the block open closed, then the Edit Block Definition dialog.</summary>
        public ICommand EditBlockCommand { get; }

        /// <summary>Gets the command of Save Block (BSAVE).</summary>
        public ICommand SaveBlockCommand { get; }

        /// <summary>Gets the command of Save As (BSAVEAS).</summary>
        public ICommand SaveAsCommand { get; }

        /// <summary>Gets the command of Attribute Definition (ATTDEF), which puts the definition into the block open.</summary>
        public ICommand AttributeDefinitionCommand { get; }

        /// <summary>Gets the command of Block Properties: Properties shows the Block group of the block open.</summary>
        public ICommand BlockPropertiesCommand { get; }

        /// <summary>Gets the command of Close Block Editor (BCLOSE).</summary>
        public ICommand CloseCommand { get; }

        /// <summary>Reads the block's state again, after an edit, a save or an undo.</summary>
        internal void Refresh()
        {
            Raise(nameof(Name));
            Raise(nameof(HasUnsavedChanges));
            Raise(nameof(HasVisibilityStates));
            Raise(nameof(VisibilityStates));
            Raise(nameof(VisibilityState));
        }
    }

    /// <summary>A row of the Edit Block Definition list: a block's name, and "dynamic" or "attributes" beside it.</summary>
    public sealed class BlockEditRowViewModel
    {
        internal BlockEditRowViewModel(string name, string tag)
        {
            Name = name;
            Tag = tag;
        }

        /// <summary>Gets the name: &lt;Current Drawing&gt; or a block's.</summary>
        public string Name { get; }

        /// <summary>Gets the name as the list says it: &lt;Current Drawing&gt; is a word of the language, a block's name its own.</summary>
        public string Label =>
            Name == CadBlockEditor.CurrentDrawing ? CadTexts.Get("ui.block-edit.current-drawing-name") : Name;

        /// <summary>Gets what the row says of the block: dynamic, attributes, or nothing.</summary>
        public string Tag { get; }

        /// <inheritdoc/>
        public override string ToString() => Name;
    }

    /// <summary>
    /// The logic of the Edit Block Definition dialog of BEDIT, and of the same window titled Save Block As: the list of
    /// &lt;Current Drawing&gt; then the drawing's named blocks (no layout, no external reference, no anonymous block), the name
    /// typed or chosen, the preview of the block chosen and its description. A name not in the list makes a new, empty block.
    /// </summary>
    public sealed class BlockEditViewModel : ObservableObject
    {
        private readonly BlockPictures _pictures;
        private string _name;
        private BlockEditRowViewModel _selected;

        /// <summary>Makes the dialog's logic over its request.</summary>
        /// <param name="request">The request of BEDIT or BSAVEAS.</param>
        /// <exception cref="ArgumentNullException">Thrown when the request is null.</exception>
        public BlockEditViewModel(CadBlockEditRequest request)
        {
            Request = request ?? throw new ArgumentNullException(nameof(request));
            DxfDatabase database = request.Document.Database;
            var rows = new List<BlockEditRowViewModel>();

            if (!request.IsSaveAs)
            {
                rows.Add(new BlockEditRowViewModel(CadBlockEditor.CurrentDrawing, string.Empty));
            }

            foreach (DxfBlockTableRecord block in CadBlocks.Named(database))
            {
                string tag =
                    block.IsDynamicBlock ? CadTexts.Get("ui.main.dynamic")
                    : block.OfType<DxfAttributeDefinition>().Any() ? CadTexts.Get("ui.main.attributes")
                    : string.Empty;
                rows.Add(new BlockEditRowViewModel(block.Name, tag));
            }

            Rows = rows;
            _pictures = new BlockPictures(database, request.Document.Fonts, 200, 170);
            Name = request.Name;
        }

        /// <summary>Gets the request the dialog answers.</summary>
        public CadBlockEditRequest Request { get; }

        /// <summary>Gets the title: Edit Block Definition, or Save Block As.</summary>
        public string Title => Request.Title;

        /// <summary>Gets the label over the name: "Block to create or edit", or "Block name" for Save Block As.</summary>
        public string NameLabel =>
            Request.IsSaveAs ? CadTexts.Get("ui.main.block-name") : CadTexts.Get("ui.main.block-to-create-or-edit");

        /// <summary>Gets the rows of the list.</summary>
        public IReadOnlyList<BlockEditRowViewModel> Rows { get; }

        /// <summary>Gets or sets the name typed; the row of that name is selected where there is one.</summary>
        public string Name
        {
            get => _name;
            set
            {
                if (!Set(ref _name, value ?? string.Empty))
                {
                    return;
                }

                BlockEditRowViewModel row = Rows.FirstOrDefault(r =>
                    string.Equals(r.Name, _name.Trim(), StringComparison.OrdinalIgnoreCase)
                );

                if (!ReferenceEquals(row, _selected))
                {
                    _selected = row;
                    Raise(nameof(Selected));
                }

                Raise(nameof(Typed));
                Raise(nameof(Preview));
                Raise(nameof(Description));
                Raise(nameof(CanOk));
            }
        }

        /// <summary>
        /// Gets or sets the name as the box shows it: &lt;Current Drawing&gt; in the language of the app, which
        /// <see cref="Name"/> keeps in English.
        /// </summary>
        public string Typed
        {
            get => _name == CadBlockEditor.CurrentDrawing ? CurrentDrawingShown : _name;
            set =>
                Name = string.Equals(
                    (value ?? string.Empty).Trim(),
                    CurrentDrawingShown,
                    StringComparison.OrdinalIgnoreCase
                )
                    ? CadBlockEditor.CurrentDrawing
                    : value;
        }

        private static string CurrentDrawingShown =>
            CadUiLanguage.Show(CadTexts.Get("ui.block-edit.current-drawing-name"));

        /// <summary>Gets or sets the row selected, which gives the name.</summary>
        public BlockEditRowViewModel Selected
        {
            get => _selected;
            set
            {
                if (value != null && !ReferenceEquals(value, _selected))
                {
                    Name = value.Name;
                }
            }
        }

        /// <summary>Gets the picture of the block named, white on black as the canvas draws it; null for a new name or &lt;Current Drawing&gt;.</summary>
        public ImageSource Preview => IsBlock ? _pictures.Draw(_selected.Name) : null;

        /// <summary>Gets the description of the block named; empty for none.</summary>
        public string Description =>
            IsBlock ? Request.Document.Database.BlockTable[_selected.Name].Comments ?? string.Empty : string.Empty;

        /// <summary>
        /// Gets whether OK may be pressed: a name AutoCAD takes, or &lt;Current Drawing&gt;; for Save Block As, one no block of
        /// the drawing has.
        /// </summary>
        public bool CanOk
        {
            get
            {
                string name = (_name ?? string.Empty).Trim();

                if (Request.IsSaveAs)
                {
                    return CadBlocks.IsName(name) && !Request.Document.Database.BlockTable.Has(name);
                }

                return string.Equals(name, CadBlockEditor.CurrentDrawing, StringComparison.OrdinalIgnoreCase)
                    || CadBlocks.IsName(name);
            }
        }

        private bool IsBlock =>
            _selected != null
            && !string.Equals(_selected.Name, CadBlockEditor.CurrentDrawing, StringComparison.Ordinal);

        /// <summary>Closes the dialog: the name and the action written into the request.</summary>
        /// <param name="action">OK or Cancel.</param>
        public void Close(CadDialogAction action)
        {
            Request.Name = (_name ?? string.Empty).Trim();
            Request.Action = action == CadDialogAction.Ok && CanOk ? CadDialogAction.Ok : CadDialogAction.Cancel;
        }
    }
}
