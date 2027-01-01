using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// What a dialog of the block commands hands back to its command when it closes: OK, Cancel, or a pick on the canvas the
    /// command asks on the command line before it shows the dialog again, as AutoCAD hides its dialog for Pick point.
    /// </summary>
    public enum CadDialogAction
    {
        /// <summary>Cancel or the close button: nothing is made.</summary>
        Cancel,

        /// <summary>OK: the command makes what the dialog says.</summary>
        Ok,

        /// <summary>Pick point: the command asks a point, then shows the dialog again with it.</summary>
        PickPoint,

        /// <summary>Select objects: the command asks "Select objects:", then shows the dialog again with them.</summary>
        SelectObjects,

        /// <summary>The text height picked on the canvas, as a distance from the insertion point.</summary>
        PickHeight,

        /// <summary>The rotation picked on the canvas, as the angle from the insertion point.</summary>
        PickRotation,

        /// <summary>Select block: the command asks another INSERT to edit, then shows the dialog again.</summary>
        SelectBlock,

        /// <summary>Apply: the command writes the values and shows the dialog again, as the Enhanced Attribute Editor's Apply.</summary>
        Apply,

        /// <summary>
        /// Browse… with FILEDIA 0: the command asks the file on the command line instead of the file dialog, then shows the
        /// dialog again with it.
        /// </summary>
        Browse,
    }

    /// <summary>What the block dialogs check and list as the block commands do: the names AutoCAD takes and the blocks a user names.</summary>
    public static class CadBlocks
    {
        /// <summary>
        /// Gets the blocks of a drawing a user names, in ordinal order of their names, letters of either case alike first: no
        /// layout, no block AutoCAD names itself (*U1, *D2), no external reference.
        /// </summary>
        /// <param name="database">The drawing.</param>
        /// <returns>The blocks.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the drawing is null.</exception>
        public static IReadOnlyList<DxfBlockTableRecord> Named(DxfDatabase database) =>
            CadCommands.NamedBlocks(database ?? throw new ArgumentNullException(nameof(database)));

        /// <summary>Gets whether AutoCAD takes a name for a block: 1 to 255 letters, none of &lt;&gt;/\":;?*|,=` and no space at either end.</summary>
        /// <param name="name">The name.</param>
        /// <returns>True where it does: GRID_BUBBLE, not GRID*.</returns>
        public static bool IsName(string name) => CadCommands.IsBlockName(name);

        /// <summary>Gets whether AutoCAD takes a tag for an attribute: one word, with no space.</summary>
        /// <param name="tag">The tag.</param>
        /// <returns>True where it does: GRID, not GRID LETTER.</returns>
        public static bool IsTag(string tag) => CadCommands.IsTag(tag);

        /// <summary>
        /// Gets the blocks a user may rename: every named block (<see cref="Named"/>) and every top-level external reference
        /// block (not a layout, anonymous or dependent symbol).
        /// </summary>
        internal static IEnumerable<DxfBlockTableRecord> Renameable(DxfDatabase database) =>
            Named(database)
                .Concat(
                    database.BlockTable.Where(b =>
                        b.IsFromExternalReference
                        && !b.IsLayout
                        && !b.IsDependent
                        && !b.IsAnonymous
                        && !string.IsNullOrEmpty(b.Name)
                    )
                );

        /// <summary>Finds a renameable block or external reference by name, letters of either case alike.</summary>
        internal static DxfBlockTableRecord FindRenameable(DxfDatabase database, string name) =>
            Renameable(database).FirstOrDefault(b => string.Equals(b.Name, name, StringComparison.OrdinalIgnoreCase));

        /// <summary>
        /// Renames a block or external reference with every reference to it, as -RENAME Block does: each INSERT, dimension and
        /// table that draws it, its dynamic and attribute definitions with it, and for an external reference every dependent
        /// <c>Xref|*</c> symbol. Refused for a block of a layout, a dependent symbol or one AutoCAD names itself,
        /// <c>Cannot find block "X".</c>; for a name AutoCAD does not take, <c>Invalid block name.</c>; and for the name of
        /// another block, letters of either case the same, <c>Block "X" already exists.</c>
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="name">The block's name, letters of either case the same.</param>
        /// <param name="newName">The new name.</param>
        /// <returns>What came of it; the name it has already is done with nothing written.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the document is null.</exception>
        public static CadEditResult Rename(CadDocument document, string name, string newName)
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            string typed = (name ?? string.Empty).Trim();
            DxfBlockTableRecord block = FindRenameable(document.Database, typed);

            if (block == null)
            {
                return CadEditResult.Refuse(CadTexts.Format("error.block-requests.cannot-find-block", typed));
            }

            string was = block.Name;

            if (
                document.BlockEditor != null
                && string.Equals(document.BlockEditor.Name, was, StringComparison.OrdinalIgnoreCase)
            )
            {
                return CadEditResult.Refuse(CadTexts.Format("error.block-requests.block-is-open-in-the-block", was));
            }

            string wanted = (newName ?? string.Empty).Trim();

            if (!IsName(wanted))
            {
                return CadEditResult.Refuse(CadTexts.Get("cmd.common.invalid-block-name"));
            }

            if (string.Equals(wanted, was, StringComparison.Ordinal))
            {
                return CadEditResult.Done(Array.Empty<CadEditRecord>());
            }

            if (
                !string.Equals(wanted, was, StringComparison.OrdinalIgnoreCase)
                && document.Database.BlockTable.Has(wanted)
            )
            {
                return CadEditResult.Refuse(
                    CadTexts.Format(
                        "error.block-requests.block-already-exists",
                        document.Database.BlockTable[wanted].Name
                    )
                );
            }

            bool isXref = block.IsFromExternalReference;
            bool wasUnloaded = isXref && document.Xrefs.IsUnloaded(was);
            var records = new List<CadEditRecord>
            {
                new CadEditRecord(CadEditRecordKind.TableChanged, null, "Rename block", was, wanted), // not translated: the name of an edit, read by programs
            };

            if (wasUnloaded)
            {
                records.Add(
                    new CadEditRecord(
                        CadEditRecordKind.SettingChanged,
                        null,
                        CadDocument.XrefUnloadProperty,
                        was,
                        wanted
                    )
                    {
                        Replay = (doc, forward) =>
                        {
                            doc.Xrefs.SetUnloaded(forward ? was : wanted, false);
                            doc.Xrefs.SetUnloaded(forward ? wanted : was, true);
                        },
                    }
                );
            }

            CadEditResult edit = document.ApplyEdit("RENAME", records, s =>
            {
                s.Database.BlockTable[was].Name = wanted;

                if (isXref)
                {
                    CadXrefLayers.RenameDependents(s.Database, was, wanted);
                }
            });

            if (edit.Succeeded && wasUnloaded)
            {
                document.Xrefs.SetUnloaded(was, false);
                document.Xrefs.SetUnloaded(wanted, true);
            }

            return edit;
        }
    }

    /// <summary>What BLOCK and WBLOCK do with the objects a block is made of: AutoCAD's Retain, Convert to block and Delete.</summary>
    public enum CadBlockObjectAction
    {
        /// <summary>Retain: the objects stay as they are.</summary>
        Retain,

        /// <summary>Convert to block: the objects are erased and an INSERT of the new block placed where they were.</summary>
        ConvertToBlock,

        /// <summary>Delete: the objects are erased.</summary>
        Delete,
    }

    /// <summary>Where WBLOCK takes what it writes from: a block of the drawing, the whole drawing, or objects selected.</summary>
    public enum CadWriteBlockSource
    {
        /// <summary>A block of the drawing, its origin at the origin of the new drawing.</summary>
        Block,

        /// <summary>The whole of model space, its base point ($INSBASE) kept.</summary>
        EntireDrawing,

        /// <summary>Objects selected, the base point given at the origin of the new drawing.</summary>
        Objects,
    }

    /// <summary>
    /// The Block Definition dialog of BLOCK, as data its command and the window share: the window fills it and says what was
    /// pressed in <see cref="Action"/>; the command asks the picks and makes the block. A test fills it with no window.
    /// </summary>
    public sealed class CadBlockDefinitionRequest
    {
        /// <summary>Makes the request of a document, as BLOCK opens its dialog: Convert to block, Allow exploding, the drawing's units.</summary>
        /// <param name="document">The document.</param>
        /// <exception cref="ArgumentNullException">Thrown when the document is null.</exception>
        public CadBlockDefinitionRequest(CadDocument document)
        {
            Document = document ?? throw new ArgumentNullException(nameof(document));
            Units = document.Database.Insunits;
        }

        /// <summary>Gets the document the block is made in.</summary>
        public CadDocument Document { get; }

        /// <summary>Gets or sets the name of the block, GRID_BUBBLE; up to 255 letters, none of &lt;&gt;/\":;?*|,=`.</summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the base point, in world coordinates; the origin until picked or typed. The block holds its objects moved by
        /// minus this point and in the axes of the current UCS, its own base point (0, 0, 0), as AutoCAD stores it, and the INSERT
        /// that replaces the objects stands here (see <c>BLOCK</c> in the editing guide).
        /// </summary>
        public GeoPoint3 BasePoint { get; set; }

        /// <summary>Gets or sets whether the base point is asked on the command line after OK (Specify On-screen).</summary>
        public bool SpecifyBasePointOnScreen { get; set; }

        /// <summary>Gets or sets the handles of the objects the block is made of, in ordinal order.</summary>
        public IReadOnlyList<string> Objects { get; set; } = Array.Empty<string>();

        /// <summary>Gets or sets whether the objects are asked on the command line after OK (Specify On-screen).</summary>
        public bool SpecifyObjectsOnScreen { get; set; }

        /// <summary>Gets or sets what becomes of the objects; Convert to block until set, as AutoCAD's dialog opens.</summary>
        public CadBlockObjectAction ObjectAction { get; set; } = CadBlockObjectAction.ConvertToBlock;

        /// <summary>Gets or sets whether the INSERTs of the block scale it alike along every axis (Scale uniformly).</summary>
        public bool ScaleUniformly { get; set; }

        /// <summary>Gets or sets whether the INSERTs of the block may be exploded (Allow exploding); true until set.</summary>
        public bool AllowExploding { get; set; } = true;

        /// <summary>Gets or sets the unit of the block, which an INSERT scales to the drawing's; the drawing's own until set.</summary>
        public DxfUnits Units { get; set; }

        /// <summary>Gets or sets the description of the block.</summary>
        public string Description { get; set; } = string.Empty;

        /// <summary>Gets or sets whether a block of the name already defined is to be defined again, as the dialog's question answered Yes.</summary>
        public bool Redefine { get; set; }

        /// <summary>Gets or sets whether the Block Editor is to open on the block once it is made, as the dialog's "Open in block editor" box says; the window does it.</summary>
        public bool OpenInBlockEditor { get; set; }

        /// <summary>Whether the block is made annotative, as -BLOCK's Annotative option says; the dialog of the window has no such box.</summary>
        internal bool Annotative { get; set; }

        /// <summary>Whether an annotative block keeps the way up of the sheet in paper space viewports ("Orient relative to sheet").</summary>
        internal bool OrientToLayout { get; set; }

        /// <summary>Whether the caller has already decided how the block stands in the world (<see cref="Placing"/>) and said so, as WBLOCK does for its Convert to block: the block is made with it and the UCS is not looked at again.</summary>
        internal bool PlacingDecided { get; set; }

        /// <summary>The transformation of the block's coordinates into the world where <see cref="PlacingDecided"/>; null where the objects are kept as they stand.</summary>
        internal GeoTransform3 Placing { get; set; }

        /// <summary>Gets or sets what the window's dialog was closed with; Cancel until set.</summary>
        public CadDialogAction Action { get; set; }
    }

    /// <summary>
    /// The Blocks palette of INSERT, as data its command and the window share: the block chosen (of the drawing, or of
    /// another drawing's file) and the insertion options; the command asks what is to be specified on screen and places it.
    /// </summary>
    public sealed class CadInsertRequest
    {
        /// <summary>Makes the request of a document, as INSERT opens its palette: the point asked, scale 1, no rotation.</summary>
        /// <param name="document">The document.</param>
        /// <exception cref="ArgumentNullException">Thrown when the document is null.</exception>
        public CadInsertRequest(CadDocument document)
        {
            Document = document ?? throw new ArgumentNullException(nameof(document));
        }

        /// <summary>Gets the document the block is placed in.</summary>
        public CadDocument Document { get; }

        /// <summary>Gets or sets the name of the block chosen; for a file, a block of it, or empty to insert the whole file as one block.</summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the drawing file, a DWG or a DXF, the block comes from (Other drawing); null for a block of the drawing.
        /// Set when the palette opens, as after Browse… asked on the command line, the palette shows that file's blocks.
        /// </summary>
        public string FileName { get; set; }

        /// <summary>
        /// Gets or sets the drawing open in memory, with no file to read, the block comes from when <see cref="FileName"/> is null
        /// (DesignCenter's Insert Block of a drawing not saved yet); null for a block of the drawing or of a file. The block's
        /// definition is copied into the drawing by INSERT itself, as <see cref="CadDesignCenter.Add"/> copies it, so that the
        /// copy is part of INSERT's undo step and nothing is copied where the palette is cancelled.
        /// </summary>
        internal CadDesignCenterDrawing Source { get; set; }

        /// <summary>
        /// Gets or sets whether Browse… shows the window's file dialog, as FILEDIA 1 has it; false, as with FILEDIA 0, the palette
        /// closes with <see cref="CadDialogAction.Browse"/> for the file to be asked on the command line. True until set.
        /// </summary>
        public bool FileDialogs { get; set; } = true;

        /// <summary>Gets or sets whether the insertion point is asked on the command line; true until set.</summary>
        public bool SpecifyPointOnScreen { get; set; } = true;

        /// <summary>Gets or sets the insertion point where it is not asked.</summary>
        public GeoPoint3 Point { get; set; }

        /// <summary>Gets or sets whether the scale is asked on the command line.</summary>
        public bool SpecifyScaleOnScreen { get; set; }

        /// <summary>Gets or sets the scale along X, Y and Z where it is not asked; 1, 1, 1 until set. A block that scales only uniformly takes X on all three axes.</summary>
        public GeoVector3 Scale { get; set; } = new GeoVector3(1.0, 1.0, 1.0);

        /// <summary>Gets or sets whether the rotation is asked on the command line.</summary>
        public bool SpecifyRotationOnScreen { get; set; }

        /// <summary>Gets or sets the rotation where it is not asked, in radians.</summary>
        public double Rotation { get; set; }

        /// <summary>Gets or sets whether the block is placed again and again until Enter or Esc (Repeat Placement).</summary>
        public bool Repeat { get; set; }

        /// <summary>Gets or sets whether the INSERT is exploded once placed (Explode), its attributes coming out as their definitions.</summary>
        public bool Explode { get; set; }

        /// <summary>Gets or sets what the window's palette was closed with; Cancel until set, OK when a block was chosen.</summary>
        public CadDialogAction Action { get; set; }
    }

    /// <summary>
    /// The Write Block dialog of WBLOCK, as data its command and the window share: the source, its base point and objects,
    /// and the file written.
    /// </summary>
    public sealed class CadWriteBlockRequest
    {
        /// <summary>Makes the request of a document, as WBLOCK opens its dialog: Objects, Retain, the drawing's units.</summary>
        /// <param name="document">The document.</param>
        /// <exception cref="ArgumentNullException">Thrown when the document is null.</exception>
        public CadWriteBlockRequest(CadDocument document)
        {
            Document = document ?? throw new ArgumentNullException(nameof(document));
            Units = document.Database.Insunits;
        }

        /// <summary>Gets the document written from.</summary>
        public CadDocument Document { get; }

        /// <summary>Gets or sets where what is written comes from; Objects until set.</summary>
        public CadWriteBlockSource Source { get; set; } = CadWriteBlockSource.Objects;

        /// <summary>Gets or sets the block written where the source is a block.</summary>
        public string BlockName { get; set; } = string.Empty;

        /// <summary>Gets or sets the base point of objects written, which comes to the origin of the new drawing.</summary>
        public GeoPoint3 BasePoint { get; set; }

        /// <summary>Gets or sets the handles of the objects written, in ordinal order.</summary>
        public IReadOnlyList<string> Objects { get; set; } = Array.Empty<string>();

        /// <summary>Gets or sets what becomes of the objects; Retain until set, as AutoCAD's dialog opens.</summary>
        public CadBlockObjectAction ObjectAction { get; set; } = CadBlockObjectAction.Retain;

        /// <summary>Gets or sets the path of the file written: a DWG of AutoCAD 2018 where it ends in .dwg, else a DXF.</summary>
        public string FileName { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets whether the file box's Browse… shows the window's file dialog, as FILEDIA 1 has it; false, as with FILEDIA
        /// 0, the dialog closes with <see cref="CadDialogAction.Browse"/> for the file to be asked on the command line. True until
        /// set.
        /// </summary>
        public bool FileDialogs { get; set; } = true;

        /// <summary>Gets or sets the unit of the new drawing ($INSUNITS); the drawing's own until set.</summary>
        public DxfUnits Units { get; set; }

        /// <summary>Gets or sets what the window's dialog was closed with; Cancel until set.</summary>
        public CadDialogAction Action { get; set; }
    }

    /// <summary>
    /// The Attribute Definition dialog of ATTDEF, as data its command and the window share: the modes, the attribute, where
    /// it stands and its text.
    /// </summary>
    public sealed class CadAttributeDefinitionRequest
    {
        /// <summary>Makes the request of a document, as ATTDEF opens its dialog: Lock position, the point asked, left on the baseline.</summary>
        /// <param name="document">The document.</param>
        /// <param name="style">The text style; null for Standard.</param>
        /// <param name="height">The text height offered.</param>
        /// <exception cref="ArgumentNullException">Thrown when the document is null.</exception>
        public CadAttributeDefinitionRequest(CadDocument document, string style, double height)
        {
            Document = document ?? throw new ArgumentNullException(nameof(document));
            TextStyle = style;
            Height = height;
        }

        /// <summary>Gets the document the definition is made in.</summary>
        public CadDocument Document { get; }

        /// <summary>Gets or sets whether the attribute is not shown (Invisible).</summary>
        public bool Invisible { get; set; }

        /// <summary>Gets or sets whether its value is fixed, never asked (Constant).</summary>
        public bool Constant { get; set; }

        /// <summary>Gets or sets whether its value is asked twice (Verify).</summary>
        public bool Verify { get; set; }

        /// <summary>Gets or sets whether its default is taken without asking (Preset).</summary>
        public bool Preset { get; set; }

        /// <summary>Gets or sets whether it keeps its place in the block (Lock position); true until set, as AutoCAD's.</summary>
        public bool LockPosition { get; set; } = true;

        /// <summary>Gets or sets whether it is of several lines (Multiple lines), which needs a drawing of R2000 (AC1015) or later.</summary>
        public bool MultipleLines { get; set; }

        /// <summary>Gets or sets the tag, GRID: one word, written in capitals.</summary>
        public string Tag { get; set; } = string.Empty;

        /// <summary>Gets or sets what an INSERT asks for it, Grid letter; the tag where empty.</summary>
        public string Prompt { get; set; } = string.Empty;

        /// <summary>Gets or sets the default value.</summary>
        public string Default { get; set; } = string.Empty;

        /// <summary>Gets or sets whether the insertion point is asked on the command line after OK; true until set.</summary>
        public bool SpecifyOnScreen { get; set; } = true;

        /// <summary>Gets or sets the insertion point where it is not asked.</summary>
        public GeoPoint3 Point { get; set; }

        /// <summary>Gets or sets the justification; left on the baseline until set.</summary>
        public DxfAttachmentPoint Justification { get; set; } = DxfAttachmentPoint.BaseLeft;

        /// <summary>Whether the attribute definition is made annotative, as -ATTDEF's Annotative mode says.</summary>
        internal bool Annotative { get; set; }

        /// <summary>The second point of a text justified Align or Fit, where -ATTDEF asked one; null where it did not.</summary>
        internal GeoPoint3? Second { get; set; }

        /// <summary>Whether -ATTDEF placed a multiline attribute box via its opposite-corner/options flow.</summary>
        internal bool MultilineBox { get; set; }

        /// <summary>The reference rectangle width of a multiline attribute box.</summary>
        internal double BoxWidth { get; set; }

        /// <summary>The line spacing style of a multiline attribute box.</summary>
        internal DxfLineSpacingStyle LineSpacingStyle { get; set; } = DxfLineSpacingStyle.AtLeast;

        /// <summary>The line spacing factor of a multiline attribute box.</summary>
        internal double LineSpacingFactor { get; set; } = 1.0;

        /// <summary>Gets or sets the text style; null for Standard.</summary>
        public string TextStyle { get; set; }

        /// <summary>Gets or sets the text height.</summary>
        public double Height { get; set; }

        /// <summary>Gets or sets the rotation, in radians.</summary>
        public double Rotation { get; set; }

        /// <summary>Gets or sets what the window's dialog was closed with; Cancel until set.</summary>
        public CadDialogAction Action { get; set; }
    }

    /// <summary>
    /// The Edit Block Definition dialog of BEDIT, and the same window titled Save Block As for BSAVEAS, as data the command
    /// and the window share: the block chosen or typed, and what the dialog was closed with.
    /// </summary>
    public sealed class CadBlockEditRequest
    {
        /// <summary>Makes the request of a document.</summary>
        /// <param name="document">The document.</param>
        /// <param name="title">The title of the dialog: Edit Block Definition, or Save Block As.</param>
        /// <param name="name">The name offered: the block of an INSERT selected, the block open, or &lt;Current Drawing&gt;.</param>
        /// <exception cref="ArgumentNullException">Thrown when the document or the title is null.</exception>
        public CadBlockEditRequest(CadDocument document, string title, string name)
        {
            Document = document ?? throw new ArgumentNullException(nameof(document));
            Title = title ?? throw new ArgumentNullException(nameof(title));
            Name = name ?? string.Empty;
        }

        /// <summary>Gets the document.</summary>
        public CadDocument Document { get; }

        /// <summary>Gets the title of the dialog: Edit Block Definition for BEDIT, Save Block As for BSAVEAS.</summary>
        public string Title { get; }

        /// <summary>Gets whether the dialog names a new block for BSAVEAS, so that &lt;Current Drawing&gt; is not listed.</summary>
        public bool IsSaveAs => string.Equals(Title, "Save Block As", StringComparison.Ordinal);

        /// <summary>Gets or sets the name chosen or typed: a block of the drawing, a new name, or &lt;Current Drawing&gt;.</summary>
        public string Name { get; set; }

        /// <summary>Gets or sets what the window's dialog was closed with; Cancel until set.</summary>
        public CadDialogAction Action { get; set; }
    }

    /// <summary>
    /// The Edit Attribute Definition dialog of TEXTEDIT, as data the command and the window share: the tag, prompt and default
    /// of one attribute definition, filled from it; OK hands back what was typed.
    /// </summary>
    public sealed class CadAttributeDefinitionEditRequest
    {
        /// <summary>Makes the request of an attribute definition, its tag, prompt and default as they are.</summary>
        /// <param name="document">The document.</param>
        /// <param name="definition">The attribute definition.</param>
        /// <exception cref="ArgumentNullException">Thrown when the document or the definition is null.</exception>
        public CadAttributeDefinitionEditRequest(CadDocument document, DxfAttributeDefinition definition)
        {
            Document = document ?? throw new ArgumentNullException(nameof(document));

            if (definition == null)
            {
                throw new ArgumentNullException(nameof(definition));
            }

            Tag = definition.Tag ?? string.Empty;
            Prompt = definition.Prompt ?? string.Empty;
            Default = CadCommands.DefaultOf(definition) ?? string.Empty;
            MultipleLines = definition.IsMTextAttributeDefinition;
        }

        /// <summary>Gets the document the definition is in.</summary>
        public CadDocument Document { get; }

        /// <summary>Gets whether the attribute is of several lines: its default is then the contents of its MTEXT, the lines apart by <c>\P</c>.</summary>
        public bool MultipleLines { get; }

        /// <summary>Gets or sets the tag, GRID: one word, written in capitals.</summary>
        public string Tag { get; set; }

        /// <summary>Gets or sets what an INSERT asks for it, Grid letter.</summary>
        public string Prompt { get; set; }

        /// <summary>Gets or sets the default value: of a default that holds a field, the words the field shows.</summary>
        public string Default { get; set; }

        /// <summary>Gets or sets what the window's dialog was closed with; Cancel until set.</summary>
        public CadDialogAction Action { get; set; } = CadDialogAction.Cancel;
    }

    /// <summary>One attribute of an INSERT as the Enhanced Attribute Editor shows it: its value, text options and properties.</summary>
    public sealed class CadAttributeRow
    {
        /// <summary>Gets or sets the handle of the ATTRIB.</summary>
        public string Handle { get; set; }

        /// <summary>Gets or sets the tag.</summary>
        public string Tag { get; set; }

        /// <summary>Gets or sets the prompt of its definition; empty where the block has none of the tag.</summary>
        public string Prompt { get; set; } = string.Empty;

        /// <summary>Gets or sets the value.</summary>
        public string Value { get; set; } = string.Empty;

        /// <summary>Gets or sets the text style.</summary>
        public string TextStyle { get; set; }

        /// <summary>Gets or sets the justification.</summary>
        public DxfAttachmentPoint Justification { get; set; }

        /// <summary>Gets or sets the height.</summary>
        public double Height { get; set; }

        /// <summary>Gets or sets the rotation, in radians.</summary>
        public double Rotation { get; set; }

        /// <summary>Gets or sets whether the text is written backwards (mirrored in X).</summary>
        public bool Backwards { get; set; }

        /// <summary>Gets or sets whether the text is upside down (mirrored in Y).</summary>
        public bool UpsideDown { get; set; }

        /// <summary>Gets or sets the width factor.</summary>
        public double WidthFactor { get; set; }

        /// <summary>Gets or sets the oblique angle, in radians.</summary>
        public double Oblique { get; set; }

        /// <summary>Gets or sets the layer.</summary>
        public string Layer { get; set; }

        /// <summary>Gets or sets the linetype, ByLayer and the rest by name.</summary>
        public string Linetype { get; set; }

        /// <summary>Gets or sets the colour as its index: 256 ByLayer, 0 ByBlock, 1 to 255 the index colours.</summary>
        public int ColorIndex { get; set; }

        /// <summary>Gets or sets the lineweight in hundredths of a millimetre; -1 ByLayer, -2 ByBlock, -3 the default.</summary>
        public int LineWeight { get; set; }

        /// <summary>Gets a copy of the row.</summary>
        /// <returns>The copy.</returns>
        public CadAttributeRow Clone() => (CadAttributeRow)MemberwiseClone();
    }

    /// <summary>
    /// The Enhanced Attribute Editor of EATTEDIT (and ATTEDIT), as data its command and the window share: the INSERT edited
    /// and a row for each of its attributes; the command writes the rows changed on Apply and OK.
    /// </summary>
    public sealed class CadAttributeEditRequest
    {
        internal CadAttributeEditRequest(
            CadDocument document,
            string insert,
            string block,
            IReadOnlyList<CadAttributeRow> rows
        )
        {
            Document = document ?? throw new ArgumentNullException(nameof(document));
            Insert = insert;
            Block = block;
            Rows = rows;
        }

        /// <summary>Makes the request over the attributes of an INSERT as the drawing has them, as EATTEDIT opens on it.</summary>
        /// <param name="document">The document.</param>
        /// <param name="insert">The handle of the INSERT.</param>
        /// <returns>The request; null where the handle is not that of an INSERT with attributes.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the document is null.</exception>
        public static CadAttributeEditRequest Of(CadDocument document, string insert)
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            return document.FindEntity(insert) is DxfBlockReference reference && reference.AttributeCollection.Count > 0
                ? CadCommands.Rows(document, insert)
                : null;
        }

        /// <summary>Gets the document.</summary>
        public CadDocument Document { get; }

        /// <summary>Gets the handle of the INSERT edited.</summary>
        public string Insert { get; }

        /// <summary>Gets the name of its block.</summary>
        public string Block { get; }

        /// <summary>Gets a row for each attribute, in the order of the INSERT, as the drawing has them; the window edits these.</summary>
        public IReadOnlyList<CadAttributeRow> Rows { get; }

        /// <summary>Gets or sets what the window's dialog was closed with, or Apply; Cancel until set.</summary>
        public CadDialogAction Action { get; set; }

        /// <summary>
        /// Gets whether something was typed, and shown, that neither <see cref="Apply"/> nor OK has kept: what Select block
        /// takes back, so that the editor asks first. False for a request no command is editing.
        /// </summary>
        public bool HasUnapplied => Unapplied?.Invoke() ?? false;

        /// <summary>What the command editing the INSERT answers <see cref="HasUnapplied"/> with; null for a request made by <see cref="Of"/>.</summary>
        internal Func<bool> Unapplied { get; set; }

        /// <summary>What the command editing the INSERT does on <see cref="Preview"/>; null for a request made by <see cref="Of"/>.</summary>
        internal Action Previewing { get; set; }

        /// <summary>What the command editing the INSERT does on <see cref="Apply"/>; null for a request made by <see cref="Of"/>.</summary>
        internal Action Applying { get; set; }

        /// <summary>
        /// Writes the rows as they stand into the drawing while the editor stays open, so that the canvas shows a value as it is
        /// typed, as AutoCAD's editor shows it: a value typed D in place of C is drawn D at once. Cancel takes back what was so
        /// written since the editor opened or Apply was last pressed; OK keeps it. A row of a height or width factor not above
        /// nought is not written. Nothing happens for a request no command is editing, as one made by <see cref="Of"/>.
        /// </summary>
        public void Preview() => Previewing?.Invoke();

        /// <summary>
        /// Apply, the editor staying open, as AutoCAD's: the rows written and kept, so that a Cancel after it takes back only
        /// what is changed after it. Nothing happens for a request no command is editing, as one made by <see cref="Of"/>.
        /// </summary>
        public void Apply() => Applying?.Invoke();
    }
}
