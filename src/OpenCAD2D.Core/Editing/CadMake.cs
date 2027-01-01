using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The arguments of one <see cref="CadMake.Run"/> call: names with a text, a number, a yes or no, a list of texts, a list of
    /// numbers or a table of texts, which the app's Remote channel carries as JSON and a drawing worked on in this process
    /// takes as they are.
    /// </summary>
    public sealed class CadMakeArgs
    {
        private readonly Dictionary<string, object> _values = new Dictionary<string, object>(StringComparer.Ordinal);

        /// <summary>Gets the arguments set, by name.</summary>
        public IReadOnlyDictionary<string, object> Values => _values;

        /// <summary>Sets an argument: a <see cref="string"/>, a <see cref="double"/>, a <see cref="bool"/>, a <c>string[]</c>, a <c>double[]</c> or a <c>string[][]</c>; null leaves it out.</summary>
        /// <param name="name">The name.</param>
        /// <param name="value">The value.</param>
        /// <returns>These arguments, so that a call is made in one chain.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the name is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the value is of a kind the arguments do not carry.</exception>
        public CadMakeArgs Set(string name, object value)
        {
            if (name == null)
            {
                throw new ArgumentNullException(nameof(name));
            }

            if (value == null)
            {
                _values.Remove(name);
                return this;
            }

            if (
                !(
                    value is string
                    || value is double
                    || value is bool
                    || value is string[]
                    || value is double[]
                    || value is string[][]
                )
            )
            {
                throw new ArgumentException(
                    "An argument is a text, a number, a bool or a list of them.",
                    nameof(value)
                );
            }

            _values[name] = value;
            return this;
        }

        /// <summary>Gets a text; the fallback where the argument is not given.</summary>
        public string Text(string name, string fallback = null) =>
            _values.TryGetValue(name, out object value) && value is string text ? text : fallback;

        /// <summary>Gets a number; null where the argument is not given.</summary>
        public double? Number(string name) =>
            _values.TryGetValue(name, out object value) && value is double number ? number : (double?)null;

        /// <summary>Gets a yes or no; the fallback where the argument is not given.</summary>
        public bool Flag(string name, bool fallback = false) =>
            _values.TryGetValue(name, out object value) && value is bool flag ? flag : fallback;

        /// <summary>Gets a list of texts; an empty list where the argument is not given.</summary>
        public IReadOnlyList<string> Texts(string name) =>
            _values.TryGetValue(name, out object value) && value is string[] texts ? texts : Array.Empty<string>();

        /// <summary>Gets a list of numbers; an empty list where the argument is not given.</summary>
        public IReadOnlyList<double> Numbers(string name) =>
            _values.TryGetValue(name, out object value) && value is double[] numbers ? numbers : Array.Empty<double>();

        /// <summary>Gets a table of texts, row by row; an empty table where the argument is not given.</summary>
        public IReadOnlyList<string[]> Rows(string name) =>
            _values.TryGetValue(name, out object value) && value is string[][] rows ? rows : Array.Empty<string[]>();
    }

    /// <summary>
    /// The edits a program outside the command line makes that no command makes in one call: the Properties palette's rows
    /// set on objects, the words of a text changed, the cells of a table filled, a layout's sheet, a layer renamed or deleted, a
    /// viewport's scale and frozen layers. Each is one undo step of the document, made by the code the presenter runs, so a
    /// drawing worked on in this process (<see cref="Run"/>) and the app's (the Remote channel's <c>make</c> request, which
    /// calls this) do the same.
    /// </summary>
    /// <remarks>
    /// <list type="table">
    /// <listheader><term>what</term><description>arguments, and what comes back</description></listheader>
    /// <item><term>set_rows</term><description><c>handles</c>, <c>rows</c> (pairs of a row's label and the text typed into it); the handles.</description></item>
    /// <item><term>edit_text</term><description><c>handle</c> of a TEXT or an MTEXT and any of <c>contents</c> (the spaces at its ends are kept, as TEXT keeps them; words of spaces alone are refused), <c>height</c>, <c>rotation</c> (degrees counter-clockwise from east, whatever ANGBASE and ANGDIR are), <c>style</c>, <c>justify</c> (as <c>MiddleCenter</c>); the handle.</description></item>
    /// <item><term>table_cells</term><description><c>handle</c> of a table, <c>cells</c> (rows of texts from the top left cell; an empty text leaves its cell); the handle.</description></item>
    /// <item><term>page_setup</term><description><c>layout</c>, <c>paper</c> (a sheet of <see cref="CadPaper.Standard"/> as <c>ISO A3</c>, or <c>420x297</c> in millimetres), <c>landscape</c>; the layout's name.</description></item>
    /// <item><term>layout_wizard</term><description><c>name</c> of a new layout and any of <c>paper</c> (as <c>page_setup</c> takes it), <c>landscape</c> (true where left out), <c>inches</c> (true in an imperial drawing where left out; the spaces are then 0.2 where left out), <c>device</c>, <c>title_block</c> (a DWG or DXF file), <c>xref</c>, <c>viewports</c> (<c>none</c>, <c>single</c>, <c>engineering</c> or <c>array</c>; single where left out), <c>scale</c> (<c>fit</c> where left out, or as <c>1:50</c>), <c>rows</c>, <c>columns</c>, <c>row_spacing</c> and <c>column_spacing</c>: the layout the Create Layout wizard makes (<see cref="CadLayoutWizard.Create"/>), shown, in one undo step; its name.</description></item>
    /// <item><term>rename_layout</term><description><c>name</c> of a layout, <c>new_name</c>, as LAYOUT Rename does; not Model, not a name the drawing has; the new name.</description></item>
    /// <item><term>delete_layout</term><description><c>name</c> of a layout, as LAYOUT Delete does, with what is drawn in it; not Model and not the layout shown; where it was the last sheet a new empty layout on the next tab, named as AutoCAD names it (Layout2 after Layout1), takes its place; the name.</description></item>
    /// <item><term>rename_layer</term><description><c>name</c>, <c>new_name</c>; the new name.</description></item>
    /// <item><term>delete_layer</term><description><c>name</c>, and <c>move_to</c> to take the objects on it to another layer first; the name.</description></item>
    /// <item><term>viewport_view</term><description><c>handle</c> of a viewport, <c>scale</c> (the n of 1:n; 0.5 is 2:1) and <c>center</c> ([x, y] of model space); the handle.</description></item>
    /// <item><term>viewport_freeze</term><description><c>handle</c> of a viewport, <c>layers</c>, <c>frozen</c>; the handle.</description></item>
    /// <item><term>edit_viewport</term><description><c>handle</c> of a viewport and any of <c>frame</c> ([x1, y1, x2, y2] on the sheet, the corners in either order), <c>center</c> ([x, y] of model space), <c>scale</c> (the n of 1:n), <c>freeze</c> and <c>thaw</c> (layers frozen or thawed in this viewport alone), <c>locked</c> (the display lock) and <c>layout</c> (the layout the viewport must be on): one undo step. A frame moves and resizes the viewport as the grips stretch it, its scale kept and the model standing still on the sheet (the centre of its view moves by the step of the frame's centre over the scale), and <c>center</c> and <c>scale</c> given with it win; <c>center</c> and <c>scale</c> set the view and are refused for a viewport whose display is locked unless <c>locked</c> is false in the same call, the frame of a locked viewport may change, as AutoCAD lets it be stretched; <c>locked</c> is set last when it locks, first when it unlocks; the handle.</description></item>
    /// <item><term>handles</term><description><c>layout</c> (Model where left out); the handles of every object of the layout in the order it draws them, those of kinds a query cannot carry (a viewport) among them.</description></item>
    /// <item><term>set_transparency</term><description><c>handles</c>, <c>percent</c> (0 solid to 90, or -1 for ByLayer); the handles.</description></item>
    /// <item><term>hatchFromHandles</term><description><c>handles</c> of closed polylines, circles, whole ellipses, or lines, arcs, open polylines and elliptic arcs that join end to end, each once, all in the layout, and any of <c>layout</c> (Model where left out), <c>pattern</c> (ANSI31 where left out), <c>scale</c> (1), <c>angle</c> (degrees, 0), <c>layer</c> (the current layer where left out), <c>color</c> (an index) and <c>linetype</c>: a hatch of the area they enclose, the first outline the outer one, which follows no object; one undo step; the handle of the hatch. Only the objects of the handles are read, whatever else the drawing holds.</description></item>
    /// <item><term>set_attribute</term><description><c>handle</c> of a block reference, <c>tag</c>, <c>value</c>; the handle.</description></item>
    /// <item><term>set_dynamic_property</term><description><c>handles</c> of block references, <c>name</c> of a property of the Custom group of Properties (Width, Angle1, Visibility1) and <c>value</c> as typed there (a distance as a number, an angle in degrees, a visibility state or a lookup's label by its name, a flip as its state's name or 0 or 1; a number is taken to the parameter's value set); as <see cref="CadDynamicBlocks.SetProperty"/>, refused with its words; the handles of the block references changed. One undo step.</description></item>
    /// <item><term>reset_block</term><description><c>handles</c> of block references; each dynamic one places its block's own values again, as RESETBLOCK, and those that are not dynamic are passed over (as <see cref="CadDynamicBlocks.ResetBlock"/>); the handles of the block references reset, none where none was. One undo step.</description></item>
    /// <item><term>make_dynamic</term><description><c>block</c> (a block of the drawing), <c>spec</c> (JSON, below) and <c>replace</c> (a flag): the block made dynamic from its parameters and actions in one call, as the Block Editor makes it by hand (BPARAMETER, BACTION, BVSTATE), written into the block itself, so that every INSERT of it already placed becomes dynamic; the labels of the properties the INSERTs show, in the order of the parameters. Nothing is changed where the spec or the block is refused: a block that is not in the drawing, a layout, an anonymous block, an external reference or a block of one, a drawing older than R2010 (AC1024), the Block Editor or REFEDIT open, a key an object of the spec does not take (keys are case-sensitive) or a member of the wrong kind of value, a label used twice (a point parameter also gives its label with " X" and " Y"), a lookup that reads a visibility, flip or lookup parameter, a block dynamic already unless <c>replace</c> (then its parameters and actions are taken out and the spec's put in their place, the anonymous blocks of its INSERTs worked out anew), and the limits of the library written in a sentence that names the parameter or action (a flip that mirrors a part of what another action or parameter works on where the order of the two tells (a move across the reflection line), two flips of one entity whose lines are neither the same nor at a right angle, an arc a stretch holds by one end and a flip mirrors, an attribute definition a flip would turn over, an entity a stretch holds that has no point in its frame). One undo step, "BEDIT"; the Block Editor is not opened, so it works inside a group a command or a plan has open. With <c>constraints</c> (each <c>{"type", "on"}</c>), <c>constraintParameters</c> (<c>{"type", "name", "on", ...}</c>: horizontal, vertical, aligned, angular, radial or diameter, as BCPARAMETER) and <c>userParameters</c> (<c>{"type", "name", "value"}</c>), <c>parameters</c> and <c>actions</c> may be left out; a reference of <c>on</c> is <c>{"entity": 0}</c>, with <c>"at"</c>, <c>"vertex"</c> or <c>"segment"</c> for a part of it. The spec is <c>{"parameters": [...], "actions": [...]}</c>; a point is <c>[x, y]</c> in the block's own coordinates in millimetres, an angle is in degrees, and a value set is <c>{"values": [600, 700, 800]}</c> or <c>{"minimum": 600, "maximum": 1200, "increment": 100}</c>. A parameter is <c>{"kind", "label", ...}</c>, <c>label</c> being the name of the property an INSERT shows: <c>linear</c> (<c>from</c>, <c>to</c>, a <c>valueSet</c>); <c>polar</c> (<c>from</c>, <c>to</c>, <c>angleLabel</c>, a <c>valueSet</c> of the distance and an <c>angleValueSet</c>); <c>xy</c> (<c>from</c>, <c>to</c>, <c>yLabel</c>, a <c>valueSet</c> along x and a <c>yValueSet</c>); <c>point</c> (<c>at</c>; its properties are the label with " X" and " Y" after it); <c>rotation</c> (<c>at</c>, <c>radius</c>, <c>angle</c> the block's own, a <c>valueSet</c>); <c>flip</c> (<c>from</c>, <c>to</c>, the reflection line); <c>alignment</c> (<c>at</c>, <c>to</c>, no label) and <c>basePoint</c> (<c>at</c>, no label); <c>visibility</c> (<c>at</c> and <c>states</c>, each <c>{"name", "entities"}</c>); <c>lookup</c> (<c>at</c>, <c>inputs</c>, the labels of the properties its table reads, and <c>rows</c>, each <c>{"label", "values"}</c> with a value for each input, an angle in degrees; its lookup action is part of it). A labelled parameter also takes <c>description</c> (<c>yDescription</c> of an xy and <c>angleDescription</c> of a polar parameter), <c>showProperties</c> (false keeps the property out of Properties) and <c>labelAt</c> (<c>[x, y]</c>), and a linear, polar, xy, point or rotation parameter <c>chainActions</c>. An action is <c>{"kind", "parameter", "entities", ...}</c>, <c>parameter</c> the label of the parameter it follows: <c>move</c> (of a linear, xy, polar or point parameter), <c>scale</c> (linear), <c>stretch</c> (linear, xy or polar, with a <c>frame</c>, a rectangle <c>[x1, y1, x2, y2]</c> or a crossing polygon <c>[[x, y], ...]</c>), <c>polarStretch</c> (polar, with a <c>frame</c>), <c>array</c> (linear, with a <c>spacing</c>; xy, with a <c>spacing</c> along x and a <c>rowSpacing</c>), <c>rotate</c> (rotation) and <c>flip</c> (flip). A move and a stretch also take <c>parameterPoint</c> (<c>end</c>, the default, or <c>start</c>; of an xy parameter also <c>xCorner</c>, x of the end and y of the start, and <c>yCorner</c>), <c>multiplier</c> and <c>angleOffset</c>. The <c>entities</c> of an action or of a state are indexes into the entities of the block, from 0, in the order <c>get_block</c> lists them (an attribute definition is not counted and is held by no action), or <c>"all"</c>. Parameters are written in the order given but for the lookups, which follow the actions. A door 900 by 50 whose Width takes 600 to 1 200 in steps of 100: <c>{"parameters": [{"kind": "linear", "label": "Width", "from": [0, 0], "to": [900, 0], "valueSet": {"minimum": 600, "maximum": 1200, "increment": 100}}], "actions": [{"kind": "stretch", "parameter": "Width", "entities": [0, 1, 2], "frame": [850, -10, 950, 60]}]}</c>.</description></item>
    /// <item><term>open_block_editor</term><description><c>block</c> (a block of the drawing): the Block Editor opened on it, as BEDIT, so that the edits with no layout work in the block; its name. Refused while the editor is open.</description></item>
    /// <item><term>close_block_editor</term><description><c>save</c> (true where left out): the block saved (BSAVE) and the editor closed (BCLOSE), the session one undo step, or closed with the drawing as it was; the name of the block.</description></item>
    /// <item><term>edit_dynamic_block</term><description><c>block</c> and <c>changes</c> (JSON, a list of <c>{"op", ...}</c>: <c>add</c>, <c>change</c>, <c>remove</c>, <c>addState</c>, <c>renameState</c>, <c>deleteState</c>, <c>moveState</c>, <c>show</c>, <c>hide</c>): parameters, actions and visibility states changed where they are, one undo step "BEDIT", all or none; the block references keep the values of what is still there; the labels of their properties.</description></item>
    /// <item><term>insert_block</term><description><c>name</c> of a block, <c>at</c> ([x, y], or [x, y, z] to keep the height of the insertion point), <c>scale</c> (above 0; 1 where left out), <c>scale_x</c>, <c>scale_y</c> and <c>scale_z</c> (a scale of an axis of its own, not 0 and negative to mirror the block across that axis; <c>scale</c> stands for x and y left out and z left out is the size of x, as -INSERT gives it), <c>rotation</c> (degrees, counter-clockwise; 0 where left out), <c>rows</c> (pairs of an attribute's tag and its words; an attribute left out keeps its default, a non-preset attribute given <c>""</c> is left empty, and a preset attribute keeps its default even when a value is given for it, as AutoCAD's -INSERT does) and any of <c>layer</c> (created in the same step where missing), <c>color</c> (0 to 256), <c>linetype</c> (a linetype of the drawing, or ByLayer, ByBlock or Continuous) and <c>layout</c> (the working space where left out): an INSERT as the command makes it, with no prompt and no dialog; the handle of the INSERT.</description></item>
    /// <item><term>current_layer</term><description><c>name</c>; the name.</description></item>
    /// <item><term>add_mleader_style</term><description><c>name</c> (a name no multileader style has), <c>from</c> (the style whose settings it takes; the current style where left out, else the Standard of the drawing's units) and any of <c>text_style</c>, <c>text_height</c> (above 0), <c>arrow</c> (an arrowhead of <see cref="CadArrowheads.Names"/>), <c>arrow_size</c>, <c>landing_gap</c>, <c>landing_length</c> (0 or more), <c>landing</c> (whether a landing is made), <c>scale</c> (above 0) or <c>annotative</c> (true; not with <c>scale</c>); all lengths in millimetres; refused for a blank <c>text_style</c>, <c>arrow</c> or <c>from</c>; the name. One undo step.</description></item>
    /// <item><term>add_dim_style</term><description><c>name</c> (a name no dimension style has, no <c>$</c>), optional <c>text_style</c>, <c>scale</c>, <c>text_height</c>, <c>arrow_size</c> and <c>variables</c> (pairs of a variable name and its number); starts from ISO-25 defaults even when the drawing lacks ISO-25; the name. One undo step.</description></item>
    /// <item><term>lengthen</term><description><c>handle</c>, <c>mode</c> (<c>DE</c>, <c>T</c>, <c>P</c>), <c>value</c> and <c>end_point</c> (<c>[x, y]</c>); lengthens or shortens only that object in one undo step, rolling back on refusal.</description></item>
    /// <item><term>fillet</term><description><c>first</c>, optional <c>second</c>, <c>radius</c>, optional <c>first_point</c> and <c>second_point</c>; rounds the corner(s) trimming both without altering session trim mode or leaving FILLETRAD changed, rolling back on refusal.</description></item>
    /// <item><term>chamfer</term><description><c>first</c>, <c>second</c>, <c>distance1</c>, <c>distance2</c>, optional <c>first_point</c> and <c>second_point</c>; cuts the corner trimming both without altering session trim mode or leaving CHAMFERA/CHAMFERB/CHAMMODE changed, rolling back on refusal.</description></item>
    /// <item><term>set_mleader_style</term><description><c>name</c> of a multileader style and the settings <c>add_mleader_style</c> takes (not <c>from</c>); only those given are changed, and the multileaders drawn in the style follow; refused when no setting is given, and for a blank <c>text_style</c> or <c>arrow</c>; the name. One undo step.</description></item>
    /// <item><term>add_table_style</term><description><c>name</c> (a name no table style has), <c>from</c> (the style whose settings it takes; AutoCAD's Standard where left out) and any of <c>text_style</c> (for the title, the header and the data), <c>title_height</c>, <c>header_height</c>, <c>data_height</c> (above 0), <c>horizontal_margin</c>, <c>vertical_margin</c> (0 or more) and <c>description</c>; all lengths in millimetres; refused for a blank <c>text_style</c> or <c>from</c>; the name. One undo step.</description></item>
    /// <item><term>set_table_style</term><description><c>name</c> of a table style and the settings <c>add_table_style</c> takes (not <c>from</c>); only those given are changed, and the tables written in the style are drawn again; refused when no setting is given, and for a blank <c>text_style</c>; the name. One undo step.</description></item>
    /// <item><term>current_style</term><description><c>kind</c> (<c>mleader</c>, <c>table</c> or <c>dimension</c>) and <c>name</c>; the name. A <c>dimension</c> style becomes the current one as Set Current in the Dimension Style Manager makes it (<c>DIMSTYLE</c>, with the header's dimension variables the style's).</description></item>
    /// <item><term>add_table</term><description><c>at</c> ([x, y]), <c>columns</c> (1 to 100), <c>rows</c> (1 to 500 data rows under the title and header), and any of <c>cells</c>, <c>column_width</c> (above 0; 63.5 where left out), <c>row_lines</c> (1 to 50; 1 where left out), <c>style</c> (a table style; the current one where left out), <c>layer</c>, <c>color</c> (0 to 256) and <c>layout</c> (Model where left out): a TABLE as -TABLE makes it, with its cells filled, without typing on the command line or changing CTABLESTYLE; one undo step; the handle.</description></item>
    /// <item><term>add_mleader</term><description><c>arrow</c> ([x, y]), <c>landing</c> ([x, y]), <c>text</c>, and any of <c>style</c> (a multileader style; the current one where left out), <c>scale</c> (above 0), <c>layer</c>, <c>color</c> (0 to 256) and <c>layout</c> (Model where left out): a MULTILEADER as MLEADER makes it, without typing on the command line or changing CMLEADERSTYLE or MLEADERSCALE; one undo step; the handle.</description></item>
    /// </list>
    /// </remarks>
    public static partial class CadMake
    {
        private const string Step = "MCP";

        /// <summary>Makes one of the edits listed in the remarks.</summary>
        /// <param name="document">The drawing.</param>
        /// <param name="what">The edit.</param>
        /// <param name="args">Its arguments.</param>
        /// <returns>What the edit gives back, as the remarks say.</returns>
        /// <exception cref="ArgumentNullException">Thrown when an argument of the call is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the edit is unknown or an argument is missing or wrong.</exception>
        /// <exception cref="InvalidOperationException">Thrown when the drawing refuses the edit (a locked layer, a name taken); nothing is changed.</exception>
        public static IReadOnlyList<string> Run(CadDocument document, string what, CadMakeArgs args)
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            if (what == null)
            {
                throw new ArgumentNullException(nameof(what));
            }

            if (args == null)
            {
                throw new ArgumentNullException(nameof(args));
            }

            switch (what)
            {
                case "set_rows":
                    return SetRows(document, args.Texts("handles"), args.Rows("rows"), args.Number("transparency"));
                case "edit_text":
                    return EditText(document, args);
                case "table_cells":
                    return TableCells(document, args);
                case "page_setup":
                    return PageSetup(document, args);
                case "layout_wizard":
                    return LayoutWizard(document, args);
                case "rename_layout":
                    return RenameLayout(document, args);
                case "delete_layout":
                    return DeleteLayout(document, args);
                case "rename_layer":
                    return One(
                        Check(CadLayerEditor.Rename(document, Required(args, "name"), Required(args, "new_name"))),
                        Required(args, "new_name")
                    );
                case "delete_layer":
                    return DeleteLayer(document, args);
                case "viewport_view":
                    return ViewportView(document, args);
                case "viewport_freeze":
                    return ViewportFreeze(document, args);
                case "edit_viewport":
                    return EditViewport(document, args);
                case "add_mleader_style":
                    return AddMLeaderStyle(document, args);
                case "add_dim_style":
                    return AddDimStyle(document, args);
                case "lengthen":
                    return Lengthen(document, args);
                case "fillet":
                    return Fillet(document, args);
                case "chamfer":
                    return Chamfer(document, args);
                case "set_mleader_style":
                    return SetMLeaderStyle(document, args);
                case "add_table_style":
                    return AddTableStyle(document, args);
                case "set_table_style":
                    return SetTableStyle(document, args);
                case "current_style":
                    return CurrentStyle(document, args);
                case "add_table":
                    return AddTable(document, args);
                case "add_mleader":
                    return AddMLeader(document, args);
                case "current_layer":
                    return One(
                        Check(CadLayerEditor.SetCurrent(document, Required(args, "name"))),
                        Required(args, "name")
                    );
                case "set_attribute":
                    return SetAttribute(document, args);
                case "set_dynamic_property":
                    return SetDynamicProperty(document, args);
                case "reset_block":
                    return ResetBlock(document, args);
                case "make_dynamic":
                    return MakeDynamic(document, args);
                case "open_block_editor":
                    return OpenBlockEditor(document, args);
                case "close_block_editor":
                    return CloseBlockEditor(document, args);
                case "edit_block":
                    return CadDynamicBlockMaker.EditBlock(document, Required(args, "block"), args.Text("settings"));
                case "save_block_as":
                    return CadDynamicBlockMaker.SaveCopy(
                        document,
                        Required(args, "block"),
                        Required(args, "new_name"),
                        args.Flag("replace")
                    );
                case "edit_dynamic_block":
                    return CadDynamicBlockMaker.Edit(document, Required(args, "block"), args.Text("changes"));
                case "insert_block":
                    return InsertBlock(document, args);
                case "set_transparency":
                    return SetTransparency(document, args);
                case "hatchFromHandles":
                    return HatchFromHandles(document, args);
                case "handles":
                    return Handles(document, args.Text("layout"));
                default:
                    throw new ArgumentException("OpenCAD2D does not know the edit " + what + ".", nameof(what));
            }
        }

        private static string Required(CadMakeArgs args, string name) =>
            string.IsNullOrWhiteSpace(args.Text(name))
                ? throw new ArgumentException("The edit needs " + name + ".")
                : args.Text(name).Trim();

        private static IReadOnlyList<string> One(object ignored, string value) => new[] { value };

        private static object Check(CadEditResult result)
        {
            if (!result.Succeeded)
            {
                throw new InvalidOperationException(result.Message);
            }

            return null;
        }

        /// <summary>Runs work as one undo step, taking all of it back where it fails (even inside an outer undo group).</summary>
        private static void Grouped(CadDocument document, Action work) => InOneStep(document, Step, () =>
            {
                work();
                return Array.Empty<string>();
            });

        private static DxfEntity Existing(CadDocument document, string handle)
        {
            DxfEntity entity = string.IsNullOrWhiteSpace(handle) ? null : document.FindEntity(handle.Trim());

            if (entity == null || entity.IsErased)
            {
                throw new ArgumentException("The drawing " + document.Title + " has no object " + handle + ".");
            }

            return entity;
        }

        private static IReadOnlyList<string> SetRows(
            CadDocument document,
            IReadOnlyList<string> handles,
            IReadOnlyList<string[]> rows,
            double? transparency = null
        )
        {
            if (handles.Count == 0 || (rows.Count == 0 && !transparency.HasValue))
            {
                throw new ArgumentException("Give the handles and the rows to set.");
            }

            if (
                transparency.HasValue
                && (
                    double.IsNaN(transparency.Value)
                    || double.IsInfinity(transparency.Value)
                    || transparency.Value < -1.0
                    || transparency.Value > 90.0
                    || transparency.Value != Math.Floor(transparency.Value)
                )
            )
            {
                throw new ArgumentException(
                    "Give handles and a whole transparency of 0 to 90 per cent, or -1 for ByLayer."
                );
            }

            foreach (string handle in handles)
            {
                Existing(document, handle);
            }

            foreach (string[] row in rows)
            {
                if (row == null || row.Length != 2)
                {
                    throw new ArgumentException("A row is a label and a value.");
                }
            }

            // Apply non-Layer properties and transparency before Layer so moving onto a locked layer
            // does not block the other properties in the same call.
            List<string[]> otherRows = rows.Where(r =>
                    !string.Equals(r[0], "Layer", StringComparison.OrdinalIgnoreCase)
                )
                .ToList();
            List<string[]> layerRows = rows.Where(r => string.Equals(r[0], "Layer", StringComparison.OrdinalIgnoreCase))
                .ToList();

            Grouped(document, () =>
            {
                foreach (string[] row in otherRows)
                {
                    Check(CadPropertyEditor.Set(document, handles.ToList(), row[0], row[1]));
                }

                if (transparency.HasValue)
                {
                    ApplyTransparency(document, handles, transparency.Value);
                }

                foreach (string[] row in layerRows)
                {
                    Check(CadPropertyEditor.Set(document, handles.ToList(), row[0], row[1]));
                }
            });
            return handles;
        }

        private static string Degrees(double value) => value.ToString("R", CultureInfo.InvariantCulture);

        /// <summary>
        /// The angle, in degrees, that the Properties writer must be given for an object to stand at <paramref name="degrees"/>
        /// counter-clockwise from east: the writer counts an angle from ANGBASE and clockwise under ANGDIR, as the palette does,
        /// so a drawing with either set is given the angle it counts that direction as. The same number where neither is set.
        /// </summary>
        private static double CountedAngle(DxfDatabase database, double degrees)
        {
            if (
                double.IsNaN(degrees)
                || double.IsInfinity(degrees)
                || (Math.Abs(database.Angbase) < Tolerance.Default.EqualAngleRad && !database.Angdir)
            )
            {
                return degrees;
            }

            return CadUnits.FromDirection(degrees * Math.PI / 180.0, database.Angbase, database.Angdir)
                * 180.0
                / Math.PI;
        }

        private static IReadOnlyList<string> EditText(CadDocument document, CadMakeArgs args)
        {
            string handle = Required(args, "handle");
            DxfEntity entity = Existing(document, handle);
            bool single = entity is DxfDBText;

            if (!single && !(entity is DxfMText))
            {
                throw new ArgumentException(
                    "The object " + handle + " is a " + CadDocument.KindName(entity) + ", not a TEXT or an MTEXT."
                );
            }

            var rows = new List<string[]>();

            if (args.Text("contents") != null)
            {
                rows.Add(new[] { "Contents", args.Text("contents") });
            }

            if (args.Number("height").HasValue)
            {
                rows.Add(new[] { single ? "Height" : "Text height", Degrees(args.Number("height").Value) }); // not translated: what the MCP server and Remote read
            }

            if (args.Number("rotation").HasValue)
            {
                rows.Add(new[] { "Rotation", Degrees(CountedAngle(document.Database, args.Number("rotation").Value)) });
            }

            string style = args.Text("style");
            string justify = args.Text("justify");

            if (style != null && !document.Database.TextStyleTable.Has(style))
            {
                throw new ArgumentException("The drawing has no text style " + style + ".");
            }

            DxfAttachmentPoint? place = null;

            if (justify != null)
            {
                string cleanJustify = justify.Trim().Replace("_", string.Empty);

                if (
                    cleanJustify.Length == 0
                    || !char.IsLetter(cleanJustify[0])
                    || !Enum.TryParse(cleanJustify, true, out DxfAttachmentPoint parsed)
                    || !Enum.IsDefined(typeof(DxfAttachmentPoint), parsed)
                    || parsed < DxfAttachmentPoint.TopLeft
                    || parsed > DxfAttachmentPoint.BottomRight
                )
                {
                    throw new ArgumentException(
                        "The justification is one of TopLeft, TopCenter, TopRight, MiddleLeft, MiddleCenter, MiddleRight, BottomLeft, BottomCenter, BottomRight."
                    );
                }

                place = parsed;
            }

            if (rows.Count == 0 && style == null && place == null)
            {
                throw new ArgumentException("Give contents, height, rotation, style or justify to set.");
            }

            if (CadLayerEditor.IsLocked(document.Database, entity.Layer))
            {
                throw new InvalidOperationException(CadTexts.Format("cmd.make.the-object-is-on-a-locked", handle));
            }

            Grouped(document, () =>
            {
                // The style first, all of it: a height given in the same call wins over the style's.
                if (style != null)
                {
                    EditWordsOf(document, handle, live =>
                    {
                        if (live is DxfDBText text)
                        {
                            string before = CadCommands.StartKey(text);
                            CadPropertyEditor.GiveStyle(document, text, style);
                            CadCommands.RealignIfDriven(document, text, before);
                        }
                        else if (live is DxfMText mtext)
                        {
                            mtext.TextStyleName = style;
                        }
                    });
                }

                if (rows.Count > 0)
                {
                    SetRows(document, new[] { handle }, rows);
                }

                if (place != null)
                {
                    EditWordsOf(document, handle, live =>
                    {
                        if (live is DxfDBText text)
                        {
                            CadPropertyEditor.Rejustify(document, text, place.Value);
                        }
                        else if (live is DxfMText mtext)
                        {
                            mtext.Attachment = place.Value;
                        }
                    });
                }
            });
            return new[] { handle };
        }

        /// <summary>One edit of a TEXT or an MTEXT, as a part of a step of <see cref="EditText"/>.</summary>
        private static void EditWordsOf(CadDocument document, string handle, Action<DxfEntity> change) =>
            Check(
                document.ApplyEdit(
                    Step,
                    new[] { new CadEditRecord(CadEditRecordKind.Reshaped, handle, "Text") },
                    scope => change(scope.Document.FindEntity(handle))
                )
            );

        private static IReadOnlyList<string> TableCells(CadDocument document, CadMakeArgs args)
        {
            string handle = Required(args, "handle");

            if (!(Existing(document, handle) is DxfTable table))
            {
                throw new ArgumentException("The object " + handle + " is not a table.");
            }

            IReadOnlyList<string[]> rows = args.Rows("cells");

            if (rows.Count > table.NumRows || rows.Any(r => r == null || r.Length > table.NumColumns))
            {
                throw new ArgumentException(
                    "The table has "
                        + table.NumRows
                        + " rows and "
                        + table.NumColumns
                        + " columns: the cells given do not fit."
                );
            }

            Grouped(document, () => WriteTableCells(document, handle, rows));
            return new[] { handle };
        }

        private static void WriteTableCells(CadDocument document, string handle, IReadOnlyList<string[]> rows)
        {
            for (int r = 0; r < rows.Count; r++)
            {
                for (int c = 0; c < rows[r].Length; c++)
                {
                    if (!string.IsNullOrEmpty(rows[r][c]))
                    {
                        Check(CadTableEditor.SetText(document, handle, r, c, rows[r][c]));
                    }
                }
            }
        }

        private static IReadOnlyList<string> RenameLayout(CadDocument document, CadMakeArgs args)
        {
            CadSpace space = Layout(document, Required(args, "name"));
            string name = Required(args, "new_name");

            if (
                name.Length > 255
                || name.IndexOfAny(CadCommands.LayoutBadCharacters.ToCharArray()) >= 0
                || name.Any(char.IsControl)
            )
            {
                throw new ArgumentException(
                    "A layout needs a name of 1 to 255 characters, without any of "
                        + CadCommands.LayoutBadCharacters
                        + " in it: "
                        + name
                        + " is not one."
                );
            }

            if (document.Spaces.Any(s => s != space && string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase)))
            {
                throw new ArgumentException("The drawing has a layout named " + name + " already.");
            }

            DxfLayout layout = space.Layout;
            Check(
                document.ApplyEdit(
                    "LAYOUT",
                    new[]
                    {
                        new CadEditRecord(CadEditRecordKind.TableChanged, null, "Rename layout", space.Name, name) // not translated: the name of an edit, read by programs
                        {
                            ChangesLayouts = true,
                        },
                    },
                    s => CadNotices.RenameLayout(s.Database, layout, name)
                )
            );
            return new[] { name };
        }

        private static IReadOnlyList<string> DeleteLayout(CadDocument document, CadMakeArgs args)
        {
            string name = Required(args, "name");
            CadSpace space = Layout(document, name);

            if (space == (document.CurrentSpace ?? document.ModelSpace))
            {
                throw new InvalidOperationException(
                    CadTexts.Format("cmd.make.the-layout-is-the-one-shown", space.Name)
                );
            }

            DxfLayout layout = space.Layout;
            Check(
                document.ApplyEdit(
                    "LAYOUT",
                    new[]
                    {
                        new CadEditRecord(CadEditRecordKind.TableChanged, null, "Delete layout", space.Name, null) // not translated: the name of an edit, read by programs
                        {
                            ChangesLayouts = true,
                        },
                    },
                    s => CadCommands.RemoveLayout(s.Database, layout)
                )
            );
            return new[] { space.Name };
        }

        private static CadSpace Layout(CadDocument document, string name)
        {
            CadSpace space = document.Spaces.FirstOrDefault(s =>
                !s.IsBlockEditor && !s.IsModel && string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase)
            );
            return space
                ?? throw new ArgumentException(
                    "The drawing " + document.Title + " has no layout named " + name + " (Model has no sheet)."
                );
        }

        /// <summary>
        /// Finds a sheet by its name (<c>ISO A3</c>, letters of either case, spaces optional) or makes one from a size in millimetres
        /// (<c>420x297</c>, each side 50 to 20 000), with margins of 5.
        /// </summary>
        /// <param name="paper">The sheet.</param>
        /// <returns>The sheet.</returns>
        /// <exception cref="ArgumentException">Thrown when the text is neither.</exception>
        public static CadPaper Paper(string paper)
        {
            if (string.IsNullOrWhiteSpace(paper))
            {
                throw new ArgumentException(
                    "The paper is one of "
                        + string.Join(
                            ", ",
                            CadPaper.Standard.Select(p => p.Name).Distinct(StringComparer.OrdinalIgnoreCase)
                        )
                        + ", or a size in millimetres as 420x297."
                );
            }

            paper = paper.Trim();
            CadPaper found = CadPaper.Standard.FirstOrDefault(p =>
                string.Equals(p.Name, paper, StringComparison.OrdinalIgnoreCase)
                || string.Equals(
                    p.Name.Replace(" ", string.Empty),
                    paper.Replace(" ", string.Empty),
                    StringComparison.OrdinalIgnoreCase
                )
            );

            if (found == null)
            {
                string[] parts = paper.ToLowerInvariant().Split('x');

                if (
                    parts.Length != 2
                    || !double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double width)
                    || !double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double height)
                    || !(width >= 50.0 && height >= 50.0 && width <= 20000.0 && height <= 20000.0)
                )
                {
                    throw new ArgumentException(
                        "The paper is one of "
                            + string.Join(
                                ", ",
                                CadPaper.Standard.Select(p => p.Name).Distinct(StringComparer.OrdinalIgnoreCase)
                            )
                            + ", or a size in millimetres as 420x297."
                    );
                }

                found = new CadPaper(
                    width.ToString(CultureInfo.InvariantCulture)
                        + " x "
                        + height.ToString(CultureInfo.InvariantCulture),
                    width,
                    height,
                    5.0,
                    5.0,
                    5.0,
                    5.0
                );
            }

            return found;
        }

        private static IReadOnlyList<string> PageSetup(CadDocument document, CadMakeArgs args)
        {
            CadSpace space = Layout(document, Required(args, "layout"));
            CadPaper found = Paper(Required(args, "paper"));
            CadPlotSettings settings = CadPlotSettings.Read(document, space);
            settings.Paper = found;
            settings.Landscape = args.Flag("landscape", true);
            settings.Area = CadPlotArea.Layout;
            settings.FitToPaper = false;
            settings.PaperUnits = 1.0;
            settings.DrawingUnits = 1.0;
            Check(settings.ApplyTo(document, space));
            return new[] { space.Name };
        }

        private static IReadOnlyList<string> DeleteLayer(CadDocument document, CadMakeArgs args)
        {
            string name = Required(args, "name");
            string target = args.Text("move_to");

            if (string.IsNullOrWhiteSpace(target))
            {
                return One(Check(CadLayerEditor.Delete(document, name)), name);
            }

            return One(Check(CadLayerEditor.Merge(document, new[] { name }, target.Trim())), name);
        }

        private static DxfViewport Viewport(CadDocument document, string handle)
        {
            if (!(Existing(document, handle) is DxfViewport viewport) || viewport.Number == 1)
            {
                throw new ArgumentException(
                    "The object " + handle + " is not a viewport of a layout that shows model space."
                );
            }

            return viewport;
        }

        private static IReadOnlyList<string> ViewportView(CadDocument document, CadMakeArgs args)
        {
            string handle = Required(args, "handle");
            DxfViewport viewport = Viewport(document, handle);
            double? scale = args.Number("scale");

            if (!scale.HasValue || !(scale.Value > 0.0) || double.IsInfinity(scale.Value))
            {
                throw new ArgumentException("The scale is the n of 1:n, a number above nought.");
            }

            IReadOnlyList<double> at = args.Numbers("center");

            if (at.Count != 0 && at.Count != 2)
            {
                throw new ArgumentException("The centre is [x, y].");
            }

            if (
                at.Count == 2
                && (double.IsNaN(at[0]) || double.IsInfinity(at[0]) || double.IsNaN(at[1]) || double.IsInfinity(at[1]))
            )
            {
                throw new ArgumentException("The centre is two finite numbers.");
            }

            double viewHeight = viewport.Height * scale.Value;

            if (!(viewport.Height > 0.0) || !(viewHeight > 0.0) || double.IsInfinity(viewHeight))
            {
                throw new ArgumentException("The viewport has no valid height for that scale.");
            }

            GeoPoint2 center = at.Count == 2 ? new GeoPoint2(at[0], at[1]) : viewport.ViewCenter;
            return InOneStep(document, "MVIEW", () =>
            {
                Check(document.SetViewportView(handle, center, viewHeight, "MVIEW"));
                FollowAnnotationScale(document, handle);
                return new[] { handle };
            });
        }

        // A viewport keeps the annotation scale it was given beside its scale: set to another, it is given the scale of the
        // drawing's list that matches, as add_viewport gives it, so that annotative objects show at the new size.
        private static void FollowAnnotationScale(CadDocument document, string handle)
        {
            var viewport = (DxfViewport)document.FindEntity(handle);
            string matching = CadAnnotationScale.MatchScaleName(document.Database, viewport.CustomScale);

            if (
                matching != null
                && !string.Equals(
                    matching,
                    CadAnnotationScale.ViewportScaleName(document.Database, viewport),
                    StringComparison.OrdinalIgnoreCase
                )
            )
            {
                Check(CadPropertyEditor.Set(document, new[] { handle }, "Annotation scale", matching)); // not translated: the name of a property
            }
        }

        private static IReadOnlyList<string> ViewportFreeze(CadDocument document, CadMakeArgs args)
        {
            string handle = Required(args, "handle");
            Viewport(document, handle);
            IReadOnlyList<string> layers = args.Texts("layers");

            if (layers.Count == 0)
            {
                throw new ArgumentException("Give the layers to freeze or thaw.");
            }

            Check(
                CadViewportLayerEditor.SetFrozen(
                    document,
                    new[] { handle },
                    layers,
                    args.Flag("frozen", true),
                    "VPLAYER"
                )
            );
            return new[] { handle };
        }

        private static IReadOnlyList<string> EditViewport(CadDocument document, CadMakeArgs args)
        {
            string handle = Required(args, "handle");
            DxfViewport viewport = Viewport(document, handle);
            string layout = args.Text("layout");

            if (
                !string.IsNullOrWhiteSpace(layout)
                && !Layout(document, layout.Trim()).Block.Any(e => ReferenceEquals(e, viewport))
            )
            {
                throw new ArgumentException("The viewport " + handle + " is not on the layout " + layout.Trim() + ".");
            }

            IReadOnlyList<double> frame = args.Numbers("frame");
            IReadOnlyList<double> at = args.Numbers("center");
            double? scale = args.Number("scale");
            IReadOnlyList<string> freeze = args.Texts("freeze");
            IReadOnlyList<string> thaw = args.Texts("thaw");
            bool setsLock = args.Values.ContainsKey("locked");
            bool lockIt = args.Flag("locked");

            if (
                frame.Count == 0
                && at.Count == 0
                && !scale.HasValue
                && freeze.Count == 0
                && thaw.Count == 0
                && !setsLock
            )
            {
                throw new ArgumentException(
                    "Give what to change: frame, center, scale, freeze_layers, thaw_layers or locked."
                );
            }

            bool hasFrame = args.Values.ContainsKey("frame");

            if (hasFrame && (frame.Count != 4 || frame.Any(v => double.IsNaN(v) || double.IsInfinity(v))))
            {
                throw new ArgumentException("The frame is [x1, y1, x2, y2], four numbers.");
            }

            double minX = frame.Count == 4 ? Math.Min(frame[0], frame[2]) : 0.0;
            double minY = frame.Count == 4 ? Math.Min(frame[1], frame[3]) : 0.0;
            double maxX = frame.Count == 4 ? Math.Max(frame[0], frame[2]) : 0.0;
            double maxY = frame.Count == 4 ? Math.Max(frame[1], frame[3]) : 0.0;
            double spanX = maxX - minX;
            double spanY = maxY - minY;
            double midX = minX + spanX / 2.0;
            double midY = minY + spanY / 2.0;

            if (
                frame.Count == 4
                && (
                    !Guard.IsFinite(spanX)
                    || !Guard.IsFinite(spanY)
                    || !Guard.IsFinite(midX)
                    || !Guard.IsFinite(midY)
                    || !(spanX > Tolerance.Default.EqualPoint)
                    || !(spanY > Tolerance.Default.EqualPoint)
                )
            )
            {
                throw new ArgumentException("The frame of a viewport has a width and a height.");
            }

            if (at.Count != 0 && (at.Count != 2 || at.Any(v => double.IsNaN(v) || double.IsInfinity(v))))
            {
                throw new ArgumentException("The centre is [x, y].");
            }

            if (scale.HasValue && (!(scale.Value > 0.0) || double.IsInfinity(scale.Value)))
            {
                throw new ArgumentException("The scale is the n of 1:n, a number above nought.");
            }

            foreach (string layer in freeze)
            {
                if (thaw.Any(t => string.Equals(t, layer, StringComparison.OrdinalIgnoreCase)))
                {
                    throw new ArgumentException("The layer " + layer + " is to be both frozen and thawed.");
                }
            }

            bool view = at.Count == 2 || scale.HasValue;
            bool unlocks = setsLock && !lockIt;

            if (view && viewport.Locked && !unlocks)
            {
                throw new ArgumentException(
                    "The viewport's display is locked: its view stays unless locked is false in the same call (its frame and layers may change)."
                );
            }

            if (frame.Count == 4 && viewport.NonRectClipEntity != null)
            {
                throw new ArgumentException("The frame of a clipped viewport follows its boundary.");
            }

            Grouped(document, () =>
            {
                if (unlocks && viewport.Locked)
                {
                    Check(CadPropertyEditor.Set(document, new[] { handle }, "Display locked", "No")); // not translated: the name of a property
                }

                if (frame.Count == 4)
                {
                    // As the grips stretch a viewport: the scale kept and the model standing still on the sheet, so that the view's
                    // centre moves by the step of the frame's centre over the scale (DxfViewport.FitFrame); a locked viewport's
                    // frame may change, which the grips refuse.
                    var was = (DxfViewport)document.FindEntity(handle);

                    if (CadLayerEditor.IsLocked(document.Database, was.Layer))
                    {
                        throw new InvalidOperationException(
                            CadTexts.Format("cmd.make.the-viewport-is-on-a-locked", handle)
                        );
                    }

                    var record = new CadEditRecord(
                        CadEditRecordKind.Reshaped,
                        handle,
                        "Frame",
                        CadCommands.Values(was.CenterPoint.X, was.CenterPoint.Y, was.Width, was.Height),
                        CadCommands.Values(midX, midY, spanX, spanY)
                    );
                    Check(
                        document.ApplyEdit(Step, new[] { record }, s =>
                            ((DxfViewport)s.Document.FindEntity(handle)).FitFrame(minX, minY, maxX, maxY)
                        )
                    );
                }

                if (view)
                {
                    var now = (DxfViewport)document.FindEntity(handle);
                    GeoPoint2 center = at.Count == 2 ? new GeoPoint2(at[0], at[1]) : now.ViewCenter;
                    double height = scale.HasValue ? now.Height * scale.Value : now.ViewHeight;

                    if (
                        (scale.HasValue && !(now.Height > 0.0))
                        || !(height > 0.0)
                        || double.IsNaN(height)
                        || double.IsInfinity(height)
                    )
                    {
                        throw new ArgumentException("The view height is a finite number above nought.");
                    }

                    Check(document.SetViewportView(handle, center, height, "MVIEW"));

                    if (scale.HasValue)
                    {
                        FollowAnnotationScale(document, handle);
                    }
                }

                if (freeze.Count != 0)
                {
                    Check(CadViewportLayerEditor.SetFrozen(document, new[] { handle }, freeze, true, "VPLAYER"));
                }

                if (thaw.Count != 0)
                {
                    Check(CadViewportLayerEditor.SetFrozen(document, new[] { handle }, thaw, false, "VPLAYER"));
                }

                if (setsLock && lockIt && !((DxfViewport)document.FindEntity(handle)).Locked)
                {
                    Check(CadPropertyEditor.Set(document, new[] { handle }, "Display locked", "Yes")); // not translated: the name of a property
                }
            });
            return new[] { handle };
        }

        private static IReadOnlyList<string> Handles(CadDocument document, string layout)
        {
            CadSpace space = TargetSpace(document, layout);
            return space
                .Block.Where(e => !e.IsErased && !string.IsNullOrEmpty(e.Handle))
                .Select(e => e.Handle)
                .ToList();
        }

        private static CadSpace TargetSpace(CadDocument document, string layout) =>
            string.IsNullOrWhiteSpace(layout) || string.Equals(layout, "Model", StringComparison.OrdinalIgnoreCase)
                ? document.ModelSpace
                : document.EditorSpaceNamed(layout.Trim()) ?? Layout(document, layout.Trim());

        private static GeoPoint3 Point2D(CadMakeArgs args, string name)
        {
            IReadOnlyList<double> at = args.Numbers(name);

            if (at.Count != 2 || at.Any(v => double.IsNaN(v) || double.IsInfinity(v)))
            {
                throw new ArgumentException("The edit needs " + name + " as [x, y].");
            }

            return new GeoPoint3(at[0], at[1], 0.0);
        }

        internal static string ColorLabel(double value)
        {
            if (
                double.IsNaN(value)
                || double.IsInfinity(value)
                || value < 0.0
                || value > 256.0
                || value != Math.Floor(value)
            )
            {
                throw new ArgumentException("A colour index is 0 to 256.");
            }

            int index = (int)value;
            return index == 256 ? "ByLayer"
                : index == 0 ? "ByBlock"
                : index.ToString(CultureInfo.InvariantCulture);
        }

        private static IReadOnlyList<string> SetTransparency(CadDocument document, CadMakeArgs args)
        {
            IReadOnlyList<string> handles = args.Texts("handles");
            double percent = args.Number("percent") ?? throw new ArgumentException("The edit needs percent.");

            if (
                handles.Count == 0
                || double.IsNaN(percent)
                || double.IsInfinity(percent)
                || percent < -1.0
                || percent > 90.0
                || percent != Math.Floor(percent)
            )
            {
                throw new ArgumentException(
                    "Give handles and a whole transparency of 0 to 90 per cent, or -1 for ByLayer."
                );
            }

            ApplyTransparency(document, handles, percent);
            return handles;
        }

        private static void ApplyTransparency(CadDocument document, IReadOnlyList<string> handles, double percent)
        {
            foreach (string handle in handles)
            {
                DxfEntity entity = Existing(document, handle);

                if (CadLayerEditor.IsLocked(document.Database, entity.Layer))
                {
                    throw new InvalidOperationException(CadTexts.Format("cmd.make.the-object-is-on-a-locked", handle));
                }
            }

            DxfTransparency transparency =
                percent < 0.0
                    ? DxfTransparency.ByLayer
                    : new DxfTransparency((byte)Math.Floor(255.0 * (100.0 - percent) / 100.0));
            Check(
                document.ApplyEdit(
                    Step,
                    handles
                        .Select(h => new CadEditRecord(CadEditRecordKind.PropertyChanged, h, "Transparency"))
                        .ToList(),
                    scope =>
                    {
                        foreach (string handle in handles)
                        {
                            scope.Document.FindEntity(handle).Transparency = transparency;
                        }
                    }
                )
            );
        }

        private static IReadOnlyList<string> SetAttribute(CadDocument document, CadMakeArgs args)
        {
            string handle = Required(args, "handle");
            string tag = Required(args, "tag");
            string value = args.Text("value") ?? throw new ArgumentException("The edit needs value.");

            if (value.Any(char.IsControl))
            {
                throw new ArgumentException("An attribute value is on one line with no control characters.");
            }

            if (!(Existing(document, handle) is DxfBlockReference insert))
            {
                throw new ArgumentException("The object " + handle + " is not a block reference.");
            }

            if (!insert.AttributeCollection.Any(a => string.Equals(a.Tag, tag, StringComparison.OrdinalIgnoreCase)))
            {
                throw new ArgumentException(
                    "The block reference "
                        + handle
                        + " has no attribute "
                        + tag
                        + ": it has "
                        + string.Join(
                            ", ",
                            insert
                                .AttributeCollection.Select(a => a.Tag)
                                .OrderBy(t => t, StringComparer.OrdinalIgnoreCase)
                                .ThenBy(t => t, StringComparer.Ordinal)
                        )
                        + "."
                );
            }

            if (CadLayerEditor.IsLocked(document.Database, insert.Layer))
            {
                throw new InvalidOperationException(CadTexts.Format("cmd.make.the-block-reference-is-on-a", handle));
            }

            Check(
                document.ApplyEdit(
                    Step,
                    new[] { new CadEditRecord(CadEditRecordKind.Reshaped, handle, "Attribute") },
                    scope =>
                    {
                        var live = (DxfBlockReference)scope.Document.FindEntity(handle);

                        foreach (DxfAttributeReference a in live.AttributeCollection)
                        {
                            if (string.Equals(a.Tag, tag, StringComparison.OrdinalIgnoreCase))
                            {
                                string before = CadCommands.StartKey(a);
                                a.TextString = value;
                                CadCommands.RealignIfDriven(scope.Document, a, before);
                            }
                        }
                    }
                )
            );
            return new[] { handle };
        }

        private static IReadOnlyList<string> SetDynamicProperty(CadDocument document, CadMakeArgs args)
        {
            IReadOnlyList<string> handles = args.Texts("handles");
            // Not trimmed: a block may hold a "Width" and a "Width ".
            Required(args, "name");
            string name = args.Text("name");
            string value = args.Text("value") ?? throw new ArgumentException("The edit needs value.");

            if (handles.Count == 0)
            {
                throw new ArgumentException("The edit needs handles.");
            }

            CadEditResult result = CadDynamicBlocks.SetProperty(document, handles, name, value);
            Check(result);
            return result.Records.Select(r => r.Handle).ToList();
        }

        private static IReadOnlyList<string> ResetBlock(CadDocument document, CadMakeArgs args)
        {
            IReadOnlyList<string> handles = args.Texts("handles");

            if (handles.Count == 0)
            {
                throw new ArgumentException("The edit needs handles.");
            }

            CadEditResult result = CadDynamicBlocks.ResetBlock(document, handles);
            Check(result);
            return result.Records.Select(r => r.Handle).ToList();
        }

        private static IReadOnlyList<string> MakeDynamic(CadDocument document, CadMakeArgs args) =>
            CadDynamicBlockMaker.Make(document, Required(args, "block"), args.Text("spec"), args.Flag("replace"));

        private static string ValidatedOptionalLayer(string layer)
        {
            if (string.IsNullOrWhiteSpace(layer))
            {
                return null;
            }

            string trimmed = layer.Trim();

            if (!CadLayerEditor.IsLayerName(trimmed))
            {
                throw new ArgumentException(
                    "A layer needs a name of up to 255 characters without any of < > / \\ \" : ; ? * | = ` , in it."
                );
            }

            return trimmed;
        }

        private static string EnsureLayerInStep(CadDocument document, string targetLayer)
        {
            if (string.IsNullOrEmpty(targetLayer))
            {
                return null;
            }

            if (document.Database.LayerTable.Has(targetLayer))
            {
                return document.Database.LayerTable[targetLayer].Name;
            }

            Check(CadLayerEditor.Add(document, targetLayer));
            return document.Database.LayerTable[targetLayer].Name;
        }

        private static IReadOnlyList<string> LayoutWizard(CadDocument document, CadMakeArgs args)
        {
            var setup = new CadLayoutSetup
            {
                Name = Required(args, "name"),
                Device = args.Text("device") ?? CadPlotSettings.PdfDevice,
                Landscape = args.Flag("landscape", true),
                Inches = args.Flag("inches", CadLayoutWizard.IsImperial(document)),
                TitleBlock = args.Text("title_block"),
                TitleBlockAsXref = args.Flag("xref"),
                Scale = args.Text("scale") ?? "fit",
                RowSpacing = args.Number("row_spacing") ?? 5.0,
                ColumnSpacing = args.Number("column_spacing") ?? 5.0,
            };

            if (setup.Inches && !CadPlotSettings.IsRasterDevice(setup.Device))
            {
                setup.RowSpacing = args.Number("row_spacing") ?? CadLayoutWizard.InchSpacing;
                setup.ColumnSpacing = args.Number("column_spacing") ?? CadLayoutWizard.InchSpacing;
            }

            if (args.Text("paper") is string paper)
            {
                setup.Paper = Paper(paper);
            }
            else if (setup.Inches)
            {
                setup.Paper = CadLayouts.DefaultPaper(document);
            }

            setup.Rows = Count(args, "rows", setup.Rows);
            setup.Columns = Count(args, "columns", setup.Columns);
            string viewports = args.Text("viewports")?.Trim().ToLowerInvariant() ?? "single";
            setup.Viewports =
                viewports == "none" ? CadWizardViewports.None
                : viewports == "single" ? CadWizardViewports.Single
                : viewports == "engineering" ? CadWizardViewports.EngineeringViews
                : viewports == "array" ? CadWizardViewports.Array
                : throw new ArgumentException(
                    "viewports is none, single, engineering or array, not " + viewports + "."
                );
            return new[] { CadLayoutWizard.Create(document, setup).Name };
        }

        private static int Count(CadMakeArgs args, string name, int fallback)
        {
            double? given = args.Number(name);
            return !given.HasValue ? fallback
                : given.Value >= 1.0 && given.Value <= 100.0 && given.Value == Math.Floor(given.Value)
                    ? (int)given.Value
                : throw new ArgumentException(name + " is a whole number from 1 to 100.");
        }

        private static IReadOnlyList<string> InsertBlock(CadDocument document, CadMakeArgs args)
        {
            string name = Required(args, "name");
            IReadOnlyList<double> at = args.Numbers("at");

            if ((at.Count != 2 && at.Count != 3) || at.Any(v => double.IsNaN(v) || double.IsInfinity(v)))
            {
                throw new ArgumentException("The edit needs at as [x, y] or [x, y, z].");
            }

            var point = new GeoPoint3(at[0], at[1], at.Count == 3 ? at[2] : 0.0);
            double scale = args.Number("scale") ?? 1.0;
            double rotation = args.Number("rotation") ?? 0.0;

            if (!(scale > 0.0) || double.IsInfinity(scale) || double.IsNaN(rotation) || double.IsInfinity(rotation))
            {
                throw new ArgumentException("The scale is above nought and the rotation a number.");
            }

            // A scale along an axis may be negative (it mirrors the block across that axis) but not nought; z left out is the size of x,
            // as AutoCAD's -INSERT gives it.
            double scaleX = args.Number("scale_x") ?? scale;
            double scaleY = args.Number("scale_y") ?? scale;
            double scaleZ = args.Number("scale_z") ?? Math.Abs(scaleX);

            if (
                !(Math.Abs(scaleX) > 0.0)
                || !(Math.Abs(scaleY) > 0.0)
                || !(Math.Abs(scaleZ) > 0.0)
                || double.IsInfinity(scaleX)
                || double.IsInfinity(scaleY)
                || double.IsInfinity(scaleZ)
            )
            {
                throw new ArgumentException("scale_x, scale_y and scale_z are numbers other than nought.");
            }

            DxfBlockTableRecord block =
                name.StartsWith("*", StringComparison.Ordinal) || !document.Database.BlockTable.Has(name)
                    ? throw new ArgumentException("The drawing has no block " + name + ".")
                    : document.Database.BlockTable[name];
            List<DxfAttributeDefinition> definitions = CadCommands.Definitions(block);
            var given = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (string[] row in args.Rows("rows"))
            {
                if (
                    row == null
                    || row.Length != 2
                    || !definitions.Any(d => string.Equals(d.Tag, row[0], StringComparison.OrdinalIgnoreCase))
                )
                {
                    throw new ArgumentException(
                        "The block "
                            + block.Name
                            + " has no attribute "
                            + (row != null && row.Length > 0 ? row[0] : string.Empty)
                            + "."
                    );
                }

                given[row[0]] = row[1];
            }

            string targetLayer = ValidatedOptionalLayer(args.Text("layer"));
            double? color = args.Number("color");

            if (color.HasValue)
            {
                ColorLabel(color.Value);
            }

            string linetype = args.Text("linetype")?.Trim();

            if (linetype != null)
            {
                if (linetype.Length == 0)
                {
                    throw new ArgumentException("A linetype needs a name.");
                }

                if (
                    !string.Equals(linetype, "BYLAYER", StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(linetype, "BYBLOCK", StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(linetype, "CONTINUOUS", StringComparison.OrdinalIgnoreCase)
                    && !CadLinetypes.CanBeGiven(document.Database, linetype)
                )
                {
                    throw new ArgumentException("The drawing has no linetype " + linetype + ".");
                }
            }

            string layout = args.Text("layout");
            CadSpace space = string.IsNullOrWhiteSpace(layout) ? document.WorkingSpace : TargetSpace(document, layout);

            if (
                space.IsBlockEditor
                && CadCommands.Places(
                    document.Database,
                    block.Name,
                    document.BlockEditor?.Name,
                    new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                )
            )
            {
                throw new InvalidOperationException(CadTexts.Format("cmd.make.block-references-itself", block.Name));
            }

            // The words of each attribute that is asked for, in the order of the block; a preset one keeps its default as
            // AutoCAD's -INSERT and Python's add_insert do, while a non-preset one given "" is left empty.
            List<string> values = definitions
                .Select(d => !d.Preset && given.TryGetValue(d.Tag, out string v) ? v : CadCommands.DefaultOf(d))
                .ToList();
            return InOneStep(document, Step, () =>
            {
                string effectiveLayer = EnsureLayerInStep(document, targetLayer);
                CadEditResult result = document.ApplyEdit(Step, null, scope =>
                {
                    DxfBlockTableRecord live = scope.Document.Database.BlockTable[block.Name];
                    var insert = new DxfBlockReference(point, live);
                    CadCommands.CurrentIn(scope.Document.Database, insert);

                    if (effectiveLayer != null)
                    {
                        insert.Layer = effectiveLayer;
                    }

                    if (color.HasValue)
                    {
                        insert.ColorIndex = (int)color.Value;
                    }

                    if (linetype != null)
                    {
                        insert.Linetype = linetype;
                    }

                    scope.Append(space, insert);
                    double factor = CadCommands.UnitFactor(scope.Document.Database, live);
                    insert.ScaleFactors = new GeoVector3(scaleX * factor, scaleY * factor, scaleZ * factor);
                    insert.Rotation = rotation * Math.PI / 180.0;
                    CadCommands.FillInsert(scope, space, insert, live, values);
                });
                Check(result);
                return new[] { CadCommands.AddedHandle(result) };
            });
        }

        private static IReadOnlyList<string> CurrentStyle(CadDocument document, CadMakeArgs args)
        {
            string name = Required(args, "name");

            switch (Required(args, "kind").ToLowerInvariant())
            {
                case "mleader":
                    // A drawing with no multileader style yet (a new one) has Standard once something asks for it, as MLEADER
                    // gives it; made current, it is made first, in the one step.
                    return
                        CadMLeaderStyleEditor.Find(document.Database, name) == null
                        && string.Equals(name, "Standard", StringComparison.OrdinalIgnoreCase)
                        ? InOneStep(document, "MLEADERSTYLE", () =>
                        {
                            Check(CadMLeaderStyleEditor.AddStandard(document));
                            return One(Check(CadMLeaderStyleEditor.SetCurrent(document, name)), name);
                        })
                        : One(Check(CadMLeaderStyleEditor.SetCurrent(document, name)), name);
                case "table":
                    return One(Check(CadTableStyleEditor.SetCurrent(document, name)), name);
                case "dimension":
                    return One(Check(CadDimStyleEditor.SetCurrent(document, name)), name);
                default:
                    throw new ArgumentException("The kind of style is mleader, table or dimension.");
            }
        }

        private static IReadOnlyList<string> AddTable(CadDocument document, CadMakeArgs args)
        {
            GeoPoint3 at = Point2D(args, "at");
            double? colsArg = args.Number("columns");
            double? rowsArg = args.Number("rows");
            double linesArg = args.Number("row_lines") ?? 1.0;

            if (
                !colsArg.HasValue
                || !rowsArg.HasValue
                || colsArg.Value != Math.Floor(colsArg.Value)
                || rowsArg.Value != Math.Floor(rowsArg.Value)
                || linesArg != Math.Floor(linesArg)
                || colsArg.Value < 1.0
                || colsArg.Value > 100.0
                || rowsArg.Value < 1.0
                || rowsArg.Value > 500.0
                || linesArg < 1.0
                || linesArg > 50.0
            )
            {
                throw new ArgumentException(
                    "A table has 1 to 100 columns, 1 to 500 data rows and 1 to 50 lines to a row."
                );
            }

            int columns = (int)colsArg.Value;
            int dataRows = (int)rowsArg.Value;
            int rowLines = (int)linesArg;
            double columnWidth = args.Number("column_width") ?? 63.5;

            if (!(columnWidth > 0.0) || double.IsInfinity(columnWidth))
            {
                throw new ArgumentException("The column width is a length above nought.");
            }

            IReadOnlyList<string[]> cells = args.Rows("cells");

            if (cells.Count > dataRows + 2 || cells.Any(r => r == null || r.Length > columns))
            {
                throw new ArgumentException(
                    "The table has "
                        + (dataRows + 2)
                        + " rows with the title and the header, and "
                        + columns
                        + " columns: the cells do not fit."
                );
            }

            string requestedStyle = args.Text("style")?.Trim();

            if (
                !string.IsNullOrEmpty(requestedStyle)
                && CadTableStyleEditor.Find(document.Database, requestedStyle) == null
                && !string.Equals(requestedStyle, "Standard", StringComparison.OrdinalIgnoreCase)
            )
            {
                throw new InvalidOperationException(
                    CadTexts.Format("cmd.make.the-drawing-has-no-table-style", requestedStyle)
                );
            }

            string styleName = !string.IsNullOrEmpty(requestedStyle)
                ? CadTableStyleEditor.Find(document.Database, requestedStyle)?.Name ?? "Standard"
                : CadTableStyleEditor.Current(document.Database);
            CadSpace space = TargetSpace(document, args.Text("layout"));
            string targetLayer = ValidatedOptionalLayer(args.Text("layer"));
            string checkLayer = targetLayer ?? document.Database.Clayer;

            if (cells.Count > 0 && CadLayerEditor.IsLocked(document.Database, checkLayer))
            {
                throw new InvalidOperationException(CadTexts.Format("cmd.make.layer-is-locked", checkLayer));
            }

            double? color = args.Number("color");

            if (color.HasValue)
            {
                ColorLabel(color.Value);
            }

            return InOneStep(document, Step, () =>
            {
                string effectiveLayer = EnsureLayerInStep(document, targetLayer);
                document.EnsureNamedObjectsDictionary();
                string handle = null;
                Check(document.ApplyEdit(Step, null, s =>
                    {
                        DxfTable built = CadCommands.BuildTable(
                            s,
                            space,
                            styleName,
                            new GeoPoint2(at.X, at.Y),
                            null,
                            columns,
                            columnWidth,
                            dataRows,
                            rowLines
                        );

                        if (effectiveLayer != null)
                        {
                            built.Layer = effectiveLayer;
                        }

                        if (color.HasValue)
                        {
                            built.ColorIndex = (int)color.Value;
                        }

                        handle = built.Handle;
                    }));

                if (cells.Count > 0)
                {
                    WriteTableCells(document, handle, cells);
                }

                return new[] { handle };
            });
        }

        private static IReadOnlyList<string> AddMLeader(CadDocument document, CadMakeArgs args)
        {
            GeoPoint3 arrow = Point2D(args, "arrow");
            GeoPoint3 landing = Point2D(args, "landing");
            string text = args.Text("text");

            if (string.IsNullOrEmpty(text))
            {
                throw new ArgumentException("A text needs words.");
            }

            if (
                Math.Abs(arrow.X - landing.X) <= Tolerance.Default.EqualPoint
                && Math.Abs(arrow.Y - landing.Y) <= Tolerance.Default.EqualPoint
            )
            {
                throw new ArgumentException("The landing is not at the arrow.");
            }

            double? givenScale = args.Number("scale");

            if (givenScale.HasValue && (!(givenScale.Value > 0.0) || double.IsInfinity(givenScale.Value)))
            {
                throw new ArgumentException("The scale is a number above nought.");
            }

            string requestedStyle = args.Text("style")?.Trim();

            if (
                !string.IsNullOrEmpty(requestedStyle)
                && CadMLeaderStyleEditor.Find(document.Database, requestedStyle) == null
                && !string.Equals(requestedStyle, "Standard", StringComparison.OrdinalIgnoreCase)
            )
            {
                throw new InvalidOperationException(CadTexts.Format("cmd.common.no-mleader-style", requestedStyle));
            }

            string styleName = !string.IsNullOrEmpty(requestedStyle)
                ? CadMLeaderStyleEditor.Find(document.Database, requestedStyle)?.Name ?? "Standard"
                : CadMLeaderStyleEditor.Current(document.Database);
            DxfMLeaderStyle existing = CadMLeaderStyleEditor.Find(document.Database, styleName);
            bool needsStandard = existing == null;

            if (needsStandard && string.CompareOrdinal(document.Database.Version ?? string.Empty, "AC1021") < 0)
            {
                throw new InvalidOperationException(CadTexts.Get("cmd.make.the-drawing-has-no-multileader-style"));
            }

            CadSpace space = TargetSpace(document, args.Text("layout"));
            string targetLayer = ValidatedOptionalLayer(args.Text("layer"));
            double? color = args.Number("color");

            if (color.HasValue)
            {
                ColorLabel(color.Value);
            }

            DxfMLeaderStyle styleObj = existing ?? CadMLeaderStyleEditor.StandardApart(document.Database);
            double scale = CadCommands.MLeaderScale(
                document.Database,
                styleObj,
                document.ActiveViewport,
                space.IsModel,
                out bool annotative,
                givenScale,
                !string.IsNullOrEmpty(requestedStyle)
            );

            return InOneStep(document, Step, () =>
            {
                string effectiveLayer = EnsureLayerInStep(document, targetLayer);

                if (needsStandard)
                {
                    document.EnsureNamedObjectsDictionary();
                    string previous = !string.IsNullOrEmpty(requestedStyle)
                        ? document.Database.Variable("CMLEADERSTYLE")
                        : null;
                    CadEditRecord madeStandard = CadMLeaderStyleEditor.NewStandardRecord();
                    Check(document.ApplyEdit(Step, new[] { madeStandard }, s =>
                        {
                            CadMLeaderStyleEditor.MakeStandard(s, madeStandard);

                            if (previous != null)
                            {
                                s.Database.SetVariable("CMLEADERSTYLE", previous);
                            }
                        }));
                }

                string handle = null;
                Check(document.ApplyEdit(Step, null, s =>
                    {
                        DxfMLeaderStyle found = CadMLeaderStyleEditor.Find(s.Database, styleName);
                        DxfMLeader built = CadCommands.BuildMLeader(
                            s,
                            space,
                            found,
                            scale,
                            arrow,
                            landing,
                            text,
                            null,
                            annotative
                        );

                        if (effectiveLayer != null)
                        {
                            built.Layer = effectiveLayer;
                        }

                        if (color.HasValue)
                        {
                            built.ColorIndex = (int)color.Value;
                        }

                        handle = built.Handle;
                    }));
                return new[] { handle };
            });
        }
    }
}
