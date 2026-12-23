using System;
using System.ComponentModel;
using System.Linq;
using GeometryHelper.Dxf;
using ModelContextProtocol.Server;

namespace OpenCAD2D.Mcp
{
    /// <summary>The tools that change a setting of the drawing that had none: the current dimension style, the words of a table, the sheet of a layout.</summary>
    internal sealed partial class DrawingTools
    {
        [McpServerTool(
            Name = "set_current_dimension_style",
            ReadOnly = false,
            Destructive = false,
            Idempotent = true,
            OpenWorld = false
        )]
        [Description(
            "Makes a dimension style the current one (DIMSTYLE), the one the add_*_dim tools draw in when no dim_style is given, as Set Current in the Dimension Style Manager does; the dimension variables of the header become the style's. The set_variable tool leaves DIMSTYLE alone, as it is read only. Refused for a style the drawing has not (list_dimension_styles). One undo step."
        )]
        public RecordResult SetCurrentDimensionStyle([Description("The style's name, either case.")] string name) =>
            _session.Run("set_current_dimension_style", true, drawing =>
            {
                string style = DimStyle(drawing, RecordName(name, "dimension style"));
                return StyleEdit(
                    drawing,
                    "current_style",
                    new CadMakeArgs().Set("kind", "dimension").Set("name", style)
                );
            });

        [McpServerTool(
            Name = "edit_table",
            ReadOnly = false,
            Destructive = false,
            Idempotent = true,
            OpenWorld = false
        )]
        [Description(
            "Writes the words of the cells of a table (a TABLE of add_table), a row of texts at a time from the top left cell: the first row is the title, the second the header. An empty text leaves its cell as it is, and cells not given are not touched; where no cell would show other words, nothing is changed and the answer is changed 0. Refused for an object that is not a table, for more rows or columns than the table has, for a locked cell and on a locked layer. One undo step."
        )]
        public ChangedResult EditTable(
            [Description("The handle of the table.")] string handle,
            [Description(
                "The words as rows of texts, [[title], [header, header], [data, data], ...] from the top left cell; an empty text leaves a cell as it is."
            )]
                string[][] cells
        ) => _session.Run("edit_table", true, drawing =>
            {
                string trimmed = handle?.Trim();

                if (string.IsNullOrEmpty(trimmed))
                {
                    throw new ArgumentException("A handle is not empty.");
                }

                if (cells == null || cells.Length == 0)
                {
                    throw new ArgumentException("Give the cells to write, as [[title], [header, header], ...].");
                }

                IDrawingEditing editing = Editing(drawing);
                DxfEntity target = editing.Objects(new[] { trimmed }).FirstOrDefault()?.Entity;

                if (
                    target != null
                    && drawing
                        .Layers()
                        .Any(l => string.Equals(l.Name, target.Layer, StringComparison.OrdinalIgnoreCase) && l.IsLocked)
                )
                {
                    throw new ArgumentException("The object " + trimmed + " is on a locked layer.");
                }

                // A cell is changed where the words differ from what it shows and from what its editor opens with, as the cell
                // editor takes them; an edit that changes none is answered with changed 0.
                bool differs =
                    !(target is DxfTable table)
                    || cells
                        .Select((words, r) => new { words, r })
                        .Any(line =>
                            line.r < table.NumRows
                            && line.words.Select((word, c) => new { word, c })
                                .Any(cell =>
                                    cell.c < table.NumColumns
                                    && !string.IsNullOrEmpty(cell.word)
                                    && !string.Equals(
                                        table.TextString(line.r, cell.c),
                                        cell.word,
                                        StringComparison.Ordinal
                                    )
                                    && !string.Equals(
                                        table.TextStringForEditing(line.r, cell.c),
                                        cell.word,
                                        StringComparison.Ordinal
                                    )
                                )
                        );
                editing.Make(
                    "table_cells",
                    new CadMakeArgs()
                        .Set("handle", trimmed)
                        .Set("cells", cells.Select(r => r.Select(c => c ?? string.Empty).ToArray()).ToArray())
                );
                return differs ? Changed(trimmed) : new ChangedResult { Changed = 0, Handles = Array.Empty<string>() };
            });

        [McpServerTool(
            Name = "set_page_setup",
            ReadOnly = false,
            Destructive = false,
            Idempotent = true,
            OpenWorld = false
        )]
        [Description(
            "Gives a layout (a sheet) another paper size, in millimetres, and turns it, as the Page Setup Manager does: the plot area is the layout, at 1:1 and not fitted, as create_layout sets a sheet up. The viewports and what is drawn on the sheet stay where they are. Refused for Model, for a layout the drawing has not and for a paper it does not know. One undo step."
        )]
        public LayoutResult SetPageSetup(
            [Description("The layout's name, either case; not Model.")] string layout,
            [Description(
                "A sheet as ISO A0, ISO A1, ISO A2, ISO A3, ISO A4, ANSI A to ANSI E, or a size in millimetres as 420x297 (width, height)."
            )]
                string paper,
            [Description("True for the long side across; false for the sheet turned.")] bool landscape = true
        ) => _session.Run("set_page_setup", true, drawing =>
            {
                RequireNotInEditor(drawing);
                string sheet = LayoutNamed(drawing, layout);
                CadMake.Paper(paper ?? string.Empty);
                string name = Editing(drawing)
                    .Make(
                        "page_setup",
                        new CadMakeArgs().Set("layout", sheet).Set("paper", paper.Trim()).Set("landscape", landscape)
                    )
                    .FirstOrDefault();
                return new LayoutResult { Name = name ?? sheet, Paper = paper.Trim() };
            });
    }
}
