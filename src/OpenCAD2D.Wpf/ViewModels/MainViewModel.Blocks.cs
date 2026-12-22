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

        /// <summary>Gets or sets how the workspace shows Block Definition; the action it closed with is in its request.</summary>
        public Func<BlockDefinitionViewModel, bool> ShowBlockDefinition { get; set; }

        /// <summary>Gets or sets how the workspace shows the Blocks palette; the block chosen is in its request.</summary>
        public Func<BlocksPaletteViewModel, bool> ShowBlocksPalette { get; set; }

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
        private void OnBlockRequested(CadUiRequestEventArgs e)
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
                case CadInsertRequest insert when ShowBlocksPalette != null:
                    var palette = new BlocksPaletteViewModel(insert, _recentBlocks);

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
                case string block when e.Name == "REDEFINE" && AskRedefineBlock != null:
                    e.Answer = AskRedefineBlock(block) ? "Yes" : "No";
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
