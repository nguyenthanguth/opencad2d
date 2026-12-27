using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using ModelContextProtocol.Server;

namespace OpenCAD2D.Mcp
{
    /// <summary>The tools of layouts: a sheet with its paper, the tab shown, viewports at a scale.</summary>
    internal sealed partial class DrawingTools
    {
        private static string LayoutName(string name)
        {
            string label = RecordName(name, "layout");

            if (label.Equals("Model", StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException("A layout name cannot be Model.");
            }

            return label;
        }

        private static string LayoutNamed(IDrawingBackend drawing, string name)
        {
            string layout = Layout(drawing, name);

            if (string.Equals(layout, "Model", StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException("Model is not a sheet: give the name of a layout.");
            }

            return layout;
        }

        // The name of the sheet the core gives a layout made with no paper named (CadLayouts.Add), for the answer to say.
        private static string DefaultPaper(IDrawingBackend drawing) =>
            Convert.ToInt32(drawing.Variable("MEASUREMENT"), CultureInfo.InvariantCulture) == 0 ? "ANSI A" : "ISO A3";

        [McpServerTool(
            Name = "create_layout",
            ReadOnly = false,
            Destructive = false,
            Idempotent = false,
            OpenWorld = false
        )]
        [Description(
            "Adds a layout (a sheet of paper) with its paper size, in millimetres, plotted at 1:1 on that sheet, as LAYOUT New and the page setup do (no command is typed), with no viewport on it (add_viewport adds one; LAYOUT New typed on the command line makes one unless LAYOUTCREATEVIEWPORT is 0). It is not made the current one (set_current_layout). One undo step."
        )]
        public LayoutResult CreateLayout(
            [Description("The layout's name, as A3 Plan.")] string name,
            [Description(
                "A sheet as ISO A0, ISO A1, ISO A2, ISO A3, ISO A4, ANSI A to ANSI E, or a size in millimetres as 420x297 (width, height), taken as it is, 1 unit to 1 mm. Left out: ISO A3, and in an imperial drawing (MEASUREMENT 0) ANSI A, 11 by 8.5 inches, 1 unit to 1 inch."
            )]
                string paper = null,
            [Description("True for the long side across; false for the sheet turned.")] bool landscape = true
        ) => _session.Run("create_layout", true, drawing =>
            {
                RequireNotInEditor(drawing);
                string label = LayoutName(name);

                if (drawing.Layouts.Any(l => string.Equals(l, label, StringComparison.OrdinalIgnoreCase)))
                {
                    throw new ArgumentException("Layout \"" + label + "\" already exists.");
                }

                if (paper != null)
                {
                    CadMake.Paper(paper);
                }

                IDrawingEditing editing = Editing(drawing);
                string sheetPaper = paper ?? DefaultPaper(drawing);
                editing.Group(() =>
                {
                    editing.AddLayout(label, null, landscape);

                    // With no paper named the layout made has the drawing's own sheet already.
                    if (paper != null)
                    {
                        editing.Make(
                            "page_setup",
                            new CadMakeArgs().Set("layout", label).Set("paper", paper).Set("landscape", landscape)
                        );
                    }
                });
                return new LayoutResult
                {
                    Name = drawing.Layouts.First(l => string.Equals(l, label, StringComparison.OrdinalIgnoreCase)),
                    Paper = sheetPaper,
                };
            });

        [McpServerTool(
            Name = "layout_wizard",
            ReadOnly = false,
            Destructive = false,
            Idempotent = false,
            OpenWorld = false
        )]
        [Description(
            "Makes a layout as the app's Create Layout wizard (LAYOUTWIZARD) does, and shows it: the sheet, an optional title block (a DWG or DXF file) inserted or attached at the lower left corner of the printable area, and its viewports filling that area (scaled to fit, or at a scale): one, the four engineering views (top, isometric, front, right) or rows and columns. One undo step."
        )]
        public LayoutResult LayoutWizard(
            [Description("The new layout's name.")] string name,
            [Description("A sheet as create_layout takes it, or left out for the same one.")] string paper = null,
            [Description("True for the long side across; false for the sheet turned.")] bool landscape = true,
            [Description(
                "The full path of a DWG or DXF file placed at the corner of the printable area; none where left out."
            )]
                string title_block = null,
            [Description("True to attach the title block as an external reference instead of inserting it.")]
                bool xref = false,
            [Description("none, single, engineering or array.")] string viewports = "single",
            [Description("fit (scaled to fit) or a scale as 1:50.")] string scale = "fit",
            [Description("Rows of an array, 1 to 100.")] int rows = 2,
            [Description("Columns of an array, 1 to 100.")] int columns = 2,
            [Description(
                "The space between rows of viewports, in the sheet's units: 5 mm where left out, 0.2 in an imperial drawing, whose sheet is in inches."
            )]
                double? row_spacing = null,
            [Description("The space between columns of viewports.")] double? column_spacing = null
        ) => _session.Run("layout_wizard", true, drawing =>
            {
                RequireNotInEditor(drawing);
                string label = LayoutName(name);
                if (paper != null)
                {
                    CadMake.Paper(paper);
                }

                string sheetPaper = paper ?? DefaultPaper(drawing);
                string title = string.IsNullOrWhiteSpace(title_block) ? null : McpKit.FullPath(title_block.Trim());
                Editing(drawing)
                    .Make(
                        "layout_wizard",
                        new CadMakeArgs()
                            .Set("name", label)
                            .Set("paper", paper)
                            .Set("landscape", landscape)
                            .Set("title_block", title)
                            .Set("xref", xref)
                            .Set("viewports", viewports ?? "single")
                            .Set("scale", scale ?? "fit")
                            .Set("rows", (double)rows)
                            .Set("columns", (double)columns)
                            .Set("row_spacing", row_spacing)
                            .Set("column_spacing", column_spacing)
                    );
                return new LayoutResult
                {
                    Name = drawing.Layouts.First(l => string.Equals(l, label, StringComparison.OrdinalIgnoreCase)),
                    Paper = sheetPaper,
                };
            });

        [McpServerTool(
            Name = "rename_layout",
            ReadOnly = false,
            Destructive = false,
            Idempotent = false,
            OpenWorld = false
        )]
        [Description(
            "Renames a layout (a sheet), as LAYOUT Rename does. Refused for Model, for a name the drawing has (either case) and for a name with a character AutoCAD refuses in a layout's name. One undo step."
        )]
        public LayoutResult RenameLayout(
            [Description("The layout's name now.")] string name,
            [Description("The new name.")] string new_name
        ) => _session.Run("rename_layout", true, drawing =>
            {
                RequireNotInEditor(drawing);
                string sheet = LayoutNamed(drawing, name);
                string next = LayoutName(new_name);
                Editing(drawing).Make("rename_layout", new CadMakeArgs().Set("name", sheet).Set("new_name", next));
                return new LayoutResult
                {
                    Name = drawing.Layouts.First(l => string.Equals(l, next, StringComparison.OrdinalIgnoreCase)),
                };
            });

        [McpServerTool(
            Name = "delete_layout",
            ReadOnly = false,
            Destructive = true,
            Idempotent = false,
            OpenWorld = false
        )]
        [Description(
            "Deletes a layout (a sheet) with everything drawn in it and its viewports, as LAYOUT Delete does. Refused for Model and for the layout shown (set_current_layout shows another first). Where it was the last sheet a new, empty layout on the next tab, named as AutoCAD names it (Layout2 after Layout1), takes its place, as AutoCAD leaves a drawing one. One undo step."
        )]
        public LayoutResult DeleteLayout([Description("The layout to delete.")] string name) =>
            _session.Run("delete_layout", true, drawing =>
            {
                RequireNotInEditor(drawing);
                string sheet = LayoutNamed(drawing, name);
                Editing(drawing).Make("delete_layout", new CadMakeArgs().Set("name", sheet));
                return new LayoutResult { Name = sheet };
            });

        [McpServerTool(
            Name = "set_current_layout",
            ReadOnly = false,
            Destructive = false,
            Idempotent = true,
            OpenWorld = false
        )]
        [Description(
            "Shows a layout, or Model, as clicking its tab does. It changes what the app shows and the layout the tools that type commands (the commands of modify tools such as offset, fillet and trim, and run_command) work in; the add_* tools, query tools, plot_pdf, render_png and the rest take their own layout argument and work in model space where it is left out, whatever layout is shown. One undo step in the app."
        )]
        public LayoutResult SetCurrentLayout([Description("Model, or the name of a layout.")] string name) =>
            _session.Run("set_current_layout", true, drawing =>
            {
                Editing(drawing).SetCurrentLayout(Layout(drawing, name));
                return new LayoutResult { Name = drawing.CurrentLayout };
            });

        [McpServerTool(
            Name = "add_viewport",
            ReadOnly = false,
            Destructive = false,
            Idempotent = false,
            OpenWorld = false
        )]
        [Description(
            "Adds a viewport to a layout, as MVIEW with two corners and ZOOM nXP do (no command is typed), showing model space at a scale: the frame is on the sheet in millimetres, the scale is the n of 1:n (10 for 1:10, 0.5 for 2:1), the view is centred on a point of model space, and layers can be frozen in this viewport only. The viewport is on the current layer unless layer says another (a layer that is not plotted keeps the frame off the paper). Gives the viewport's handle. One undo step."
        )]
        public LayoutResult AddViewport(
            [Description("The layout.")] string layout,
            [Description("The frame on the sheet [x1, y1, x2, y2] in millimetres.")] double[] frame,
            [Description("The scale as the n of 1:n, above 0: 10 for 1:10, 5 for 1:5, 0.5 for 2:1.")] double scale,
            [Description(
                "The point of model space at the middle of the frame [x, y]; the middle of what model space draws where left out."
            )]
                double[] center = null,
            [Description("Layers to freeze in this viewport only.")] string[] freeze_layers = null,
            [Description("A layer of the drawing for the viewport's frame; the current layer where left out.")]
                string layer = null
        ) => _session.Run("add_viewport", true, drawing =>
            {
                RequireNotInEditor(drawing);
                string sheet = LayoutNamed(drawing, layout);
                DisplayBox box = Box("frame", frame)
                    ?? throw new ArgumentException("frame is [x1, y1, x2, y2], four numbers.");

                if (!(box.Width > Tol.EqualPoint) || !(box.Height > Tol.EqualPoint))
                {
                    throw new ArgumentException("The frame of a viewport has a width and a height.");
                }

                // The scale is written as 1:n with 15 decimals: a smaller one would be written as 1:0.
                if (!(scale >= 1e-15) || double.IsInfinity(scale))
                {
                    throw new ArgumentException(
                        "The scale is the n of 1:n, a number of 0.000000000000001 or more (10 for 1:10, 0.5 for 2:1)."
                    );
                }

                double[] at = center == null ? null : new[] { Point("center", center).X, Point("center", center).Y };
                string[] layers =
                    freeze_layers == null
                        ? new string[0]
                        : freeze_layers.Select(l => FoundLayer(drawing, l).Name).ToArray();
                string on = string.IsNullOrWhiteSpace(layer) ? null : FoundLayer(drawing, layer).Name;
                IReadOnlyList<LayerRow> allLayers = drawing.Layers();
                LayerRow currentRow = allLayers.FirstOrDefault(l =>
                    string.Equals(l.Name, drawing.CurrentLayer, StringComparison.OrdinalIgnoreCase)
                );
                bool hasOtherLayer =
                    on != null
                    && (currentRow == null || !string.Equals(on, currentRow.Name, StringComparison.OrdinalIgnoreCase));
                LayerRow targetRow = !hasOtherLayer
                    ? currentRow
                    : allLayers.FirstOrDefault(l => string.Equals(l.Name, on, StringComparison.OrdinalIgnoreCase));

                if (hasOtherLayer && targetRow != null && targetRow.IsLocked)
                {
                    throw new ArgumentException(
                        "The layer \"" + targetRow.Name + "\" is locked: unlock it before adding a viewport on it."
                    );
                }

                bool switchLayer = currentRow != null && currentRow.IsLocked && hasOtherLayer;

                if (switchLayer && targetRow != null && targetRow.IsFrozen)
                {
                    throw new ArgumentException(
                        "The layer \""
                            + targetRow.Name
                            + "\" is frozen and cannot be made current while \""
                            + currentRow.Name
                            + "\" is locked."
                    );
                }

                IDrawingEditing editing = Editing(drawing);
                string handle = null;
                editing.Group(() =>
                {
                    if (switchLayer)
                    {
                        editing.SetCurrentLayer(on);

                        try
                        {
                            handle = editing.AddViewport(
                                sheet,
                                new[] { box.MinX, box.MinY, box.MaxX, box.MaxY },
                                "1:" + scale.ToString("0.###############", CultureInfo.InvariantCulture),
                                at,
                                layers
                            );
                        }
                        finally
                        {
                            editing.SetCurrentLayer(currentRow.Name);
                        }
                    }
                    else
                    {
                        handle = editing.AddViewport(
                            sheet,
                            new[] { box.MinX, box.MinY, box.MaxX, box.MaxY },
                            "1:" + scale.ToString("0.###############", CultureInfo.InvariantCulture),
                            at,
                            layers
                        );
                        Look(editing, new[] { handle }, hasOtherLayer ? on : null, null);
                    }
                });
                return new LayoutResult { Name = sheet, Handles = new[] { handle } };
            });

        [McpServerTool(
            Name = "set_viewport_scale",
            ReadOnly = false,
            Destructive = false,
            Idempotent = true,
            OpenWorld = false
        )]
        [Description(
            "Sets the scale of a viewport as the n of 1:n (10 for 1:10, 0.5 for 2:1), and where given the point of model space at the middle of its frame. Refused for a viewport whose display is locked. One undo step."
        )]
        public ChangedResult SetViewportScale(
            [Description("The handle of the viewport.")] string handle,
            [Description("The scale as the n of 1:n, above 0.")] double scale,
            [Description(
                "The point of model space at the middle of the frame [x, y]; the view's centre stays where left out."
            )]
                double[] center = null
        ) => _session.Run("set_viewport_scale", true, drawing =>
            {
                RequireNotInEditor(drawing);
                double[] at = center == null ? null : new[] { Point("center", center).X, Point("center", center).Y };
                Editing(drawing)
                    .Make(
                        "viewport_view",
                        new CadMakeArgs().Set("handle", handle).Set("scale", scale).Set("center", at)
                    );
                return Changed(handle);
            });

        [McpServerTool(
            Name = "edit_viewport",
            ReadOnly = false,
            Destructive = false,
            Idempotent = true,
            OpenWorld = false
        )]
        [Description(
            "Changes a viewport of a layout in place, as the Properties palette and the grips do, in ONE undo step (add_viewport's handle; erasing the viewport and adding it again is not needed). frame [minX, minY, maxX, maxY] in millimetres of the sheet moves and resizes it, the corners in either order, as the app's grips and AutoCAD's STRETCH do: the scale kept and the model standing still on the sheet, so that the centre of its view moves by the step of the frame's centre over the scale (a viewport 200 wide at 1:10 whose right edge is trimmed from 210 to 190 still shows model x 500 at sheet x 110, and the neighbour it let in no longer shows); center [x, y] and scale (the n of 1:n) set the view and win over that, a frame given with them is of the new view. freeze_layers and thaw_layers freeze and thaw layers in this viewport only (VP freeze). locked sets the display lock. A viewport whose display is locked keeps its view: center and scale are refused unless locked is false in the same call, which unlocks it first; its frame and layers may change, as AutoCAD lets a locked viewport be stretched, and its scale stays (the app's grips refuse it; this tool does not). locked true with a view change locks it after the change. Refused for a handle that is not a viewport of a layout (the sheet's own viewport included), a frame or locked on a viewport whose layer is locked, a clipped viewport's frame, a layer the drawing has not and a layer to freeze and thaw at once. Give at least one of them. layout, where given, is the layout the viewport must be on. set_viewport_scale and lock_viewport stay for the one thing each does. Refused with --read-only."
        )]
        public ChangedResult EditViewport(
            [Description("The handle of the viewport (add_viewport answers it).")] string handle,
            [Description(
                "The new frame on the sheet [minX, minY, maxX, maxY] in millimetres, the corners in either order; the scale is kept and the model stands still on the sheet."
            )]
                double[] frame = null,
            [Description(
                "The point of model space at the middle of the frame [x, y]; the view's centre stays where left out."
            )]
                double[] center = null,
            [Description(
                "The scale as the n of 1:n, above 0 (10 for 1:10, 0.5 for 2:1); the scale stays where left out."
            )]
                double? scale = null,
            [Description("Layers to freeze in this viewport only.")] string[] freeze_layers = null,
            [Description("Layers to thaw in this viewport only.")] string[] thaw_layers = null,
            [Description("True to lock the display, false to unlock it; the lock stays where left out.")]
                bool? locked = null,
            [Description("The layout the viewport is on, as a check; any layout where left out.")] string layout = null
        ) => _session.Run("edit_viewport", true, drawing =>
            {
                RequireNotInEditor(drawing);
                double[] cleanFrame = null;

                if (frame != null)
                {
                    DisplayBox rect = Box("frame", frame)
                        ?? throw new ArgumentException("The frame is [x1, y1, x2, y2], four numbers.");
                    cleanFrame = new[] { rect.MinX, rect.MinY, rect.MaxX, rect.MaxY };
                }

                double[] at = center == null ? null : new[] { Point("center", center).X, Point("center", center).Y };
                string[] freezing =
                    freeze_layers == null ? null : freeze_layers.Select(l => FoundLayer(drawing, l).Name).ToArray();
                string[] thawing =
                    thaw_layers == null ? null : thaw_layers.Select(l => FoundLayer(drawing, l).Name).ToArray();
                string sheet = string.IsNullOrWhiteSpace(layout) ? null : LayoutNamed(drawing, layout);
                var args = new CadMakeArgs()
                    .Set("handle", handle)
                    .Set("frame", cleanFrame)
                    .Set("center", at)
                    .Set("scale", scale)
                    .Set("freeze", freezing)
                    .Set("thaw", thawing)
                    .Set("layout", sheet);

                if (locked.HasValue)
                {
                    args.Set("locked", locked.Value);
                }

                Editing(drawing).Make("edit_viewport", args);
                return Changed(handle);
            });

        [McpServerTool(
            Name = "lock_viewport",
            ReadOnly = false,
            Destructive = false,
            Idempotent = true,
            OpenWorld = false
        )]
        [Description(
            "Locks or unlocks the display of a viewport (its scale and view stay as they are while it is locked). One undo step."
        )]
        public ChangedResult LockViewport(
            [Description("The handle of the viewport.")] string handle,
            [Description("True to lock, false to unlock.")] bool locked = true
        ) => _session.Run("lock_viewport", true, drawing =>
            {
                RequireNotInEditor(drawing);
                string trimmed = handle?.Trim();

                if (string.IsNullOrEmpty(trimmed))
                {
                    throw new ArgumentException("A handle is not empty.");
                }

                IDrawingEditing editing = Editing(drawing);
                DxfEntity entity = editing.Objects(new[] { trimmed }).FirstOrDefault()?.Entity
                    ?? throw new ArgumentException("The drawing has no object " + trimmed + ".");

                if (!(entity is DxfViewport viewport) || viewport.Number == 1)
                {
                    throw new ArgumentException("The object " + trimmed + " is not a layout viewport.");
                }

                editing.Make(
                    "set_rows",
                    new CadMakeArgs()
                        .Set("handles", new[] { trimmed })
                        .Set("rows", new[] { new[] { "Display locked", locked ? "Yes" : "No" } })
                );
                return Changed(trimmed);
            });
    }
}
