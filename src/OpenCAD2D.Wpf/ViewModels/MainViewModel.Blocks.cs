using System;
using System.Collections.Generic;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The dialogs of the block commands, each shown through a function the workspace sets, so that a test drives them with
    /// none: Block Definition (BLOCK), the Blocks palette (INSERT), Write Block (WBLOCK), Attribute Definition (ATTDEF) and
    /// the Enhanced Attribute Editor (EATTEDIT, ATTEDIT), and the question whether a block of another drawing redefines the
    /// drawing's own (INSERT). With none set, each command asks its typed form.
    /// </summary>
    public sealed partial class MainViewModel
    {
        private readonly List<string> _recentBlocks = new List<string>();

        // The block a tile of Insert's gallery gives the INSERT it starts, which then asks no palette; null for none.
        private string _galleryBlock;

        // The tab of the Blocks palette the INSERT started from Insert's gallery opens it on; null for Current drawing.
        private string _paletteTab;

        // What a tile clicked in the Blocks palette gives the INSERT it starts; null for none.
        private CadInsertRequest _paletteChoice;

        // Whether the INSERT started by the palette's Browse… is to ask the drawing on the command line (FILEDIA 0).
        private bool _paletteBrowse;

        // Whether the INSERT running is Redefine of a favorite block.
        private bool _redefining;

        /// <summary>Gets or sets how the workspace shows Block Definition; the action it closed with is in its request.</summary>
        public Func<BlockDefinitionViewModel, bool> ShowBlockDefinition { get; set; }

        /// <summary>
        /// Gets or sets how the workspace shows the Blocks palette, for INSERT and BLOCKSPALETTE. The workspace's stays open
        /// beside the drawing and leaves the request at Cancel, so that INSERT ends; a block clicked in it starts an INSERT of
        /// its own. A function that sets the request to OK before it returns has INSERT place the block at once.
        /// </summary>
        public Func<BlocksPaletteViewModel, bool> ShowBlocksPalette { get; set; }

        /// <summary>Gets or sets how the workspace closes the Blocks palette (BLOCKSPALETTECLOSE).</summary>
        public Action CloseBlocksPalette { get; set; }

        /// <summary>Gets or sets how the workspace shows Write Block; the action it closed with is in its request.</summary>
        public Func<WriteBlockViewModel, bool> ShowWriteBlock { get; set; }

        /// <summary>Gets or sets how the workspace shows Attribute Definition; the action it closed with is in its request.</summary>
        public Func<AttributeDefinitionViewModel, bool> ShowAttributeDefinition { get; set; }

        /// <summary>Gets or sets how the workspace shows Edit Attribute Definition; the action it closed with is in its request.</summary>
        public Func<EditAttributeDefinitionViewModel, bool> ShowEditAttributeDefinition { get; set; }

        /// <summary>Gets or sets how the workspace shows the Enhanced Attribute Editor; the action it closed with is in its request.</summary>
        public Func<AttributeEditorViewModel, bool> ShowAttributeEditor { get; set; }

        /// <summary>
        /// Gets or sets how the workspace asks whether a block INSERT brings from another drawing redefines the drawing's own of
        /// its name, "Block GB already exists. Redefine?", the name given; true redefines it. With none set, INSERT asks on the
        /// command line.
        /// </summary>
        public Func<string, bool> AskRedefineBlock { get; set; }

        /// <summary>Gets the blocks inserted from the palette in this run of the presenter, the latest first, as its Recent tab lists them.</summary>
        public IReadOnlyList<string> RecentBlocks => _recentBlocks;

        /// <summary>
        /// Starts INSERT placing a block of the drawing, as a tile of Insert's gallery does: the palette is not shown, the block
        /// is chosen with the palette's options (the point asked, scale 1, no rotation) and listed first under Recent.
        /// </summary>
        /// <param name="name">The name of the block.</param>
        internal void InsertBlock(string name)
        {
            if (_current == null || string.IsNullOrEmpty(name))
            {
                return;
            }

            _galleryBlock = name;

            try
            {
                StartCommand("INSERT");
            }
            finally
            {
                _galleryBlock = null;
            }
        }

        /// <summary>Starts INSERT with the Blocks palette opened on a tab, as Recent Blocks… and Blocks from Libraries… of Insert's gallery do.</summary>
        /// <param name="tab">The tab: "Recent" or "Other drawing"; null for Current drawing.</param>
        internal void OpenBlocksPalette(string tab)
        {
            _paletteTab = tab;

            try
            {
                StartCommand("INSERT");
            }
            finally
            {
                _paletteTab = null;
            }
        }

        /// <summary>Makes the Blocks palette of the drawing shown, its Browse… by FILEDIA; there is a drawing shown.</summary>
        internal BlocksPaletteViewModel NewBlocksPalette() =>
            WithFavorites(
                new BlocksPaletteViewModel(
                    new CadInsertRequest(_current.Document) { FileDialogs = _current.Session.FileDialogs },
                    _recentBlocks
                )
            );

        private BlocksPaletteViewModel WithFavorites(BlocksPaletteViewModel palette)
        {
            palette.KeepFavoritesIn(
                () => _settings,
                change => ChangeSettings(change, CadTexts.Get("ui.main.a-favorite-of-the-blocks-palette"))
            );
            return palette;
        }

        /// <summary>
        /// Redefine of a favorite block: the drawing's block of the name takes the definition the block has in the file, and
        /// nothing is placed. It is the palette's INSERT of that block, answered Yes where it asks whether to redefine and
        /// ended at the insertion point, so that one UNDO takes it back.
        /// </summary>
        /// <param name="file">The drawing the favorite is in.</param>
        /// <param name="block">The name of the block.</param>
        internal void RedefineFromFavorite(string file, string block)
        {
            if (_current == null)
            {
                return;
            }

            _redefining = true;

            try
            {
                InsertFromPalette(new CadInsertRequest(_current.Document) { Name = block, FileName = file });

                if (_current.Session.IsRunning)
                {
                    _current.Session.Escape();
                    SyncHistory();
                }
            }
            finally
            {
                _redefining = false;
            }
        }

        /// <summary>
        /// Starts INSERT for the block a tile of the Blocks palette chose, with the palette's options, ending any command
        /// running first, as a button of the ribbon does. Nothing is done where the palette is not of the drawing shown.
        /// </summary>
        /// <param name="chosen">The palette's request, its block chosen.</param>
        internal void InsertFromPalette(CadInsertRequest chosen)
        {
            if (_current == null || !ReferenceEquals(chosen.Document, _current.Document))
            {
                return;
            }

            _paletteChoice = chosen;

            try
            {
                StartCommand("INSERT");
            }
            finally
            {
                _paletteChoice = null;
            }
        }

        /// <summary>
        /// The palette's Browse… with FILEDIA 0: INSERT asks "Enter name of drawing file" on the command line and shows the
        /// palette again with that drawing's blocks.
        /// </summary>
        internal void BrowseForPalette()
        {
            if (_current == null)
            {
                return;
            }

            _paletteBrowse = true;

            try
            {
                StartCommand("INSERT");
            }
            finally
            {
                _paletteBrowse = false;
            }
        }

        /// <summary>BLOCKSPALETTE and BLOCKSPALETTECLOSE: the palette shown where the workspace shows it, or closed.</summary>
        private void OnBlocksPaletteRequested(CadUiRequestEventArgs e)
        {
            if (e.Name == "BLOCKSPALETTE" && ShowBlocksPalette != null && _current != null)
            {
                ShowBlocksPalette(NewBlocksPalette());
                e.Handled = true;
            }
            else if (e.Name == "BLOCKSPALETTECLOSE" && CloseBlocksPalette != null)
            {
                CloseBlocksPalette();
                e.Handled = true;
            }
        }

        /// <summary>
        /// Opens the Block Editor on a block once the command that makes it has ended, as the Block Definition dialog's "Open in
        /// block editor" box asks: BLOCK may still ask the base point or the objects on the canvas first.
        /// </summary>
        private void OpenBlockEditorAfterCommand(string name)
        {
            _afterCommand = () =>
            {
                if (_current == null)
                {
                    return;
                }

                if (_current.Session.IsRunning)
                {
                    OpenBlockEditorAfterCommand(name);
                    return;
                }

                StartWithAnswer("-BEDIT", name);
            };
        }

        /// <summary>A request of a block command: its dialog shown where the workspace shows it, the request answered.</summary>
        private void OnBlockRequested(CadCommandSession session, CadUiRequestEventArgs e)
        {
            switch (e.Payload)
            {
                case CadBlockDefinitionRequest block when ShowBlockDefinition != null:
                    e.Handled = ShowBlockDefinition(new BlockDefinitionViewModel(block));

                    if (block.Action == CadDialogAction.Ok && block.OpenInBlockEditor)
                    {
                        OpenBlockEditorAfterCommand(block.Name);
                    }

                    break;
                case CadInsertRequest insert when AnswerDesignCenterInsert(insert):
                    e.Handled = true;
                    break;
                case CadInsertRequest insert when _galleryBlock != null:
                    insert.Name = _galleryBlock;
                    insert.Action = CadDialogAction.Ok;
                    e.Handled = true;
                    RememberInserted(insert.Name);
                    break;
                case CadInsertRequest insert when _paletteChoice != null:
                    insert.Name = _paletteChoice.Name;
                    insert.FileName = _paletteChoice.FileName;
                    insert.Source = _paletteChoice.Source;
                    insert.Scale = _paletteChoice.Scale;
                    insert.Rotation = _paletteChoice.Rotation;
                    insert.SpecifyPointOnScreen = _paletteChoice.SpecifyPointOnScreen;
                    insert.SpecifyScaleOnScreen = _paletteChoice.SpecifyScaleOnScreen;
                    insert.SpecifyRotationOnScreen = _paletteChoice.SpecifyRotationOnScreen;
                    insert.Repeat = _paletteChoice.Repeat;
                    insert.Explode = _paletteChoice.Explode;
                    insert.Action = CadDialogAction.Ok;
                    e.Handled = true;

                    if (!_redefining && !string.IsNullOrEmpty(insert.Name))
                    {
                        RememberInserted(insert.Name);
                    }

                    break;
                case CadInsertRequest insert when _paletteBrowse:
                    // Asked once: the request INSERT makes with the file named shows the palette.
                    _paletteBrowse = false;
                    insert.Action = CadDialogAction.Browse;
                    e.Handled = true;
                    break;

                // A script or a program has no one to click a palette: INSERT asks them -INSERT's prompts.
                case CadInsertRequest insert
                    when ShowBlocksPalette != null && !session.IsScriptRunning && !session.IsProgramFeeding:
                    BlocksPaletteViewModel palette = WithFavorites(new BlocksPaletteViewModel(insert, _recentBlocks));

                    if (_paletteTab != null)
                    {
                        palette.Tab = _paletteTab;
                    }

                    e.Handled = ShowBlocksPalette(palette);

                    if (insert.Action == CadDialogAction.Ok && !string.IsNullOrEmpty(insert.Name))
                    {
                        RememberInserted(insert.Name);
                    }

                    break;
                case CadWriteBlockRequest write when ShowWriteBlock != null:
                    e.Handled = ShowWriteBlock(new WriteBlockViewModel(write));
                    break;
                case CadAttributeDefinitionRequest definition when ShowAttributeDefinition != null:
                    e.Handled = ShowAttributeDefinition(
                        new AttributeDefinitionViewModel(definition) { AskField = AskFieldInDialog }
                    );
                    break;
                case CadAttributeDefinitionEditRequest words when ShowEditAttributeDefinition != null:
                    e.Handled = ShowEditAttributeDefinition(
                        new EditAttributeDefinitionViewModel(words) { AskField = AskFieldInDialog }
                    );
                    break;
                case CadAttributeEditRequest edit when ShowAttributeEditor != null:
                    e.Handled = ShowAttributeEditor(new AttributeEditorViewModel(edit) { AskField = AskFieldInDialog });
                    break;
                case string _ when e.Name == "REDEFINE" && _redefining:
                    e.Answer = CadTexts.Get("ui.main.yes");
                    e.Handled = true;
                    break;
                case string block when e.Name == "REDEFINE" && AskRedefineBlock != null:
                    e.Answer = AskRedefineBlock(block) ? CadTexts.Get("ui.main.yes") : CadTexts.Get("ui.main.no");
                    e.Handled = true;
                    break;
            }
        }

        /// <summary>A block inserted put first under the palette's Recent tab, once.</summary>
        private void RememberInserted(string name)
        {
            _recentBlocks.RemoveAll(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));
            _recentBlocks.Insert(0, name);
        }
    }
}
