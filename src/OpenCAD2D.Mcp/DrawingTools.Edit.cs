using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using GeometryHelper.Geometry;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace OpenCAD2D.Mcp
{
    /// <summary>The tools that change what is drawn (each call one undo step), take a step back, draw a picture and type a command.</summary>
    internal sealed partial class DrawingTools
    {
        private const string HandlesText = "Handles of the entities, as [\"2F\", \"30\"] (query_entities gives them).";

        [McpServerTool(Name = "move", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
        [Description(
            "Moves entities by a displacement, as MOVE. Refused for an entity on a locked layer. One undo step."
        )]
        public ChangedResult Move(
            [Description(HandlesText)] string[] handles,
            [Description("The displacement [dx, dy] in millimetres.")] double[] delta
        ) => Change("move", handles, (drawing, list) =>
            {
                GeoPoint3 d = Point("delta", delta);
                drawing.Move(list, d.X, d.Y);
            });

        [McpServerTool(Name = "rotate", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
        [Description(
            "Rotates entities about a base point by an angle in degrees, counter-clockwise, as ROTATE. Refused for an entity on a locked layer. One undo step."
        )]
        public ChangedResult Rotate(
            [Description(HandlesText)] string[] handles,
            [Description("The base point [x, y] they turn about.")] double[] base_point,
            [Description("The angle in degrees, counter-clockwise.")] double angle
        ) => Change("rotate", handles, (drawing, list) =>
            {
                GeoPoint3 b = Point("base_point", base_point);
                drawing.Rotate(list, b.X, b.Y, Radians(angle));
            });

        [McpServerTool(Name = "scale", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
        [Description(
            "Scales entities about a base point by a factor, as SCALE. Refused for an entity on a locked layer. One undo step."
        )]
        public ChangedResult Scale(
            [Description(HandlesText)] string[] handles,
            [Description("The base point [x, y] that stays where it is.")] double[] base_point,
            [Description("The factor, above 0.")] double factor
        ) => Change("scale", handles, (drawing, list) =>
            {
                GeoPoint3 b = Point("base_point", base_point);

                if (double.IsNaN(factor) || double.IsInfinity(factor) || factor <= 0.0)
                {
                    throw new ArgumentException("The factor is a finite number above nought.");
                }

                drawing.Scale(list, b.X, b.Y, factor);
            });

        [McpServerTool(Name = "erase", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = false)]
        [Description(
            "Erases entities, as ERASE; undo brings them back. Refused for an entity on a locked layer. One undo step."
        )]
        public ChangedResult Erase([Description(HandlesText)] string[] handles) =>
            Change("erase", handles, (drawing, list) => drawing.Erase(list));

        [McpServerTool(
            Name = "set_properties",
            ReadOnly = false,
            Destructive = false,
            Idempotent = true,
            OpenWorld = false
        )]
        [Description(
            "Sets the layer, colour, linetype, linetype scale, lineweight or transparency of entities. A property left out stays as it is. Refused for an entity on a locked layer. One undo step."
        )]
        public ChangedResult SetProperties(
            [Description(HandlesText)] string[] handles,
            [Description("The layer to move them to; it must exist (list_layers).")] string layer = null,
            [Description("AutoCAD colour index 1 to 255, 256 for BYLAYER, 0 for BYBLOCK.")] int? color = null,
            [Description("A linetype of the drawing, or BYLAYER or BYBLOCK.")] string linetype = null,
            [Description("The linetype scale of each object, above 0.")] double? linetype_scale = null,
            [Description(LineWeightText + ", or -1 BYLAYER, -2 BYBLOCK, -3 default.")] double? lineweight = null,
            [Description("Transparency in per cent, 0 to 90, or -1 for BYLAYER.")] int? transparency = null
        ) => Change("set_properties", handles, (drawing, list) =>
            {
                if (linetype_scale.HasValue || lineweight.HasValue || transparency.HasValue)
                {
                    SetPropertyRows(
                        drawing,
                        list,
                        layer,
                        color,
                        linetype,
                        linetype_scale,
                        Hundredths(lineweight),
                        transparency
                    );
                    return;
                }

                if (string.IsNullOrEmpty(layer) && !color.HasValue && string.IsNullOrEmpty(linetype))
                {
                    throw new ArgumentException("Give a layer, a color or a linetype to set.");
                }

                if (color.HasValue && (color.Value < 0 || color.Value > 256))
                {
                    throw new ArgumentException("A colour index is 0 to 256.");
                }

                if (
                    !string.IsNullOrEmpty(layer)
                    && !drawing.Layers().Any(l => string.Equals(l.Name, layer, StringComparison.OrdinalIgnoreCase))
                )
                {
                    throw new ArgumentException(
                        "The drawing has no layer " + layer + ": list_layers shows the ones it has."
                    );
                }

                drawing.SetProperties(list, layer, color, linetype);
            });

        /// <summary>How a lineweight is written in the descriptions of the tools that take one.</summary>
        private const string LineWeightText =
            "A lineweight in millimetres, as AutoCAD shows it (0.5, 0.35, 0.18; the list is 0, 0.05, 0.09, 0.13, 0.15, 0.18, 0.2, 0.25, 0.3, 0.35, 0.4, 0.5, 0.53, 0.6, 0.7, 0.8, 0.9, 1, 1.06, 1.2, 1.4, 1.58, 2 and 2.11), or in hundredths of a millimetre as before (50, 35, 18); no weight is both, so a number is read the one way it fits";

        /// <summary>
        /// Reads a lineweight given in millimetres (<c>0.5</c>) or in hundredths of a millimetre (<c>50</c>) as hundredths. The two
        /// lists do not clash: a number is read as hundredths where it is a whole number of that list, and as millimetres otherwise
        /// (1 is 1.00 mm, 0.5 is 0.50 mm). A negative whole number (-1, -2, -3) is passed on as it is.
        /// </summary>
        /// <param name="given">The number the caller gave; null for none.</param>
        /// <returns>The lineweight in hundredths of a millimetre; null for none given.</returns>
        /// <exception cref="ArgumentException">Thrown for a number that is none of AutoCAD's lineweights either way.</exception>
        private static int? Hundredths(double? given)
        {
            if (!given.HasValue)
            {
                return null;
            }

            double value = given.Value;

            if (double.IsNaN(value) || double.IsInfinity(value) || Math.Abs(value) > 1e6)
            {
                throw new ArgumentException("The lineweight is a finite number.");
            }

            double whole = Math.Round(value);

            if (Math.Abs(value - whole) < 1e-9 && (value < 0.0 || LineWeights.Contains((int)whole)))
            {
                return (int)whole;
            }

            double hundredths = Math.Round(value * 100.0);

            if (Math.Abs(value * 100.0 - hundredths) < 1e-6 && LineWeights.Contains((int)hundredths))
            {
                return (int)hundredths;
            }

            // A whole number that is no weight is reported as the hundredths it was most likely meant as.
            if (Math.Abs(value - whole) < 1e-9)
            {
                return (int)whole;
            }

            throw new ArgumentException(
                "The lineweight "
                    + value.ToString("0.####", CultureInfo.InvariantCulture)
                    + " is none of AutoCAD's: "
                    + LineWeightList
                    + " millimetres."
            );
        }

        /// <summary>The lineweights AutoCAD has, in millimetres, as the descriptions of the tools write them.</summary>
        private static string LineWeightList =>
            string.Join(", ", LineWeights.Select(w => (w / 100.0).ToString("0.##", CultureInfo.InvariantCulture)));

        /// <summary>The words of a refusal of a lineweight that is a whole number (read as hundredths of a millimetre) and no weight of AutoCAD's.</summary>
        private static string NoSuchWeight(int hundredths, string also) =>
            "The lineweight "
            + (hundredths / 100.0).ToString("0.00", CultureInfo.InvariantCulture)
            + " mm ("
            + hundredths
            + " in hundredths of a millimetre) is none of AutoCAD's: "
            + LineWeightList
            + " millimetres"
            + also
            + ".";

        /// <summary>The lineweights AutoCAD has, in hundredths of a millimetre.</summary>
        private static readonly int[] LineWeights =
        {
            0,
            5,
            9,
            13,
            15,
            18,
            20,
            25,
            30,
            35,
            40,
            50,
            53,
            60,
            70,
            80,
            90,
            100,
            106,
            120,
            140,
            158,
            200,
            211,
        };

        [McpServerTool(
            Name = "add_layer",
            ReadOnly = false,
            Destructive = false,
            Idempotent = false,
            OpenWorld = false
        )]
        [Description(
            "Adds a layer with the look given, as the Layer manager's New layer does. Refused when the drawing has the name (either case), when the name has a character AutoCAD refuses (< > / \\ \" : ; ? * | = `), or when the linetype is not in the drawing. One undo step."
        )]
        public LayerInfo AddLayer(
            [Description("The layer's name.")] string name,
            [Description("AutoCAD colour index 1 to 255; 7 (white or black by the ground) where left out.")]
                int color = 7,
            [Description("A linetype of the drawing; Continuous where left out.")] string linetype = "Continuous",
            [Description(LineWeightText + "; or -3 for the default weight, which is where left out.")]
                double? lineweight = null,
            [Description("False to make the layer off.")] bool on = true,
            [Description("True to make the layer frozen.")] bool frozen = false,
            [Description("True to make the layer locked.")] bool locked = false,
            [Description("False to keep the layer off the plot.")] bool plot = true
        ) => _session.Run("add_layer", true, drawing =>
            {
                int? weight = Hundredths(lineweight);
                string trimmed = name?.Trim();

                if (string.IsNullOrEmpty(trimmed))
                {
                    throw new ArgumentException("A layer needs a name.");
                }

                if (color < 1 || color > 255)
                {
                    throw new ArgumentException("A layer's colour index is 1 to 255.");
                }

                if (weight.HasValue && weight.Value != -3 && !LineWeights.Contains(weight.Value))
                {
                    throw new ArgumentException(NoSuchWeight(weight.Value, ", or -3 for the default weight"));
                }

                string type = string.IsNullOrWhiteSpace(linetype) ? "Continuous" : linetype.Trim();

                if (!drawing.Linetypes().Any(l => string.Equals(l, type, StringComparison.OrdinalIgnoreCase)))
                {
                    throw new ArgumentException("The drawing has no linetype " + type + ".");
                }

                if (drawing.Layers().Any(l => string.Equals(l.Name, trimmed, StringComparison.OrdinalIgnoreCase)))
                {
                    throw new ArgumentException("Layer \"" + trimmed + "\" already exists.");
                }

                var row = new LayerRow
                {
                    Name = trimmed,
                    Color = color,
                    Linetype = type,
                    LineWeight = weight ?? -3,
                    IsOn = on,
                    IsFrozen = frozen,
                    IsLocked = locked,
                    IsPlottable = plot,
                    Description = string.Empty,
                };
                drawing.AddLayer(row);
                return new LayerInfo
                {
                    Name = row.Name,
                    Color = row.Color,
                    Linetype = row.Linetype,
                    LineWeight = row.LineWeight,
                    On = row.IsOn,
                    Frozen = row.IsFrozen,
                    Locked = row.IsLocked,
                    Plottable = row.IsPlottable,
                    Description = string.Empty,
                };
            });

        private ChangedResult Change(string tool, string[] handles, Action<IDrawingBackend, List<string>> work) =>
            _session.Run(tool, true, drawing =>
            {
                List<string> list = Handles(handles);
                work(drawing, list);
                return new ChangedResult { Changed = list.Count, Handles = list };
            });

        [McpServerTool(Name = "undo", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = false)]
        [Description(
            "Takes back the last undo step: the last thing an add, move, rotate, scale, erase or set_properties call did. In a server attached to an app this takes back the last step of the app's undo list, which may be what the user drew last; for an app of this version nothing is typed on its command line, and it is refused, naming the command, while the user has a command running."
        )]
        public UndoResult Undo() => _session.Run("undo", true, drawing =>
            {
                bool undone = drawing.Undo();
                return new UndoResult
                {
                    Undone = undone,
                    Message = undone ? "The last step was taken back." : "There was nothing to take back.",
                };
            });

        [McpServerTool(Name = "render_png", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
        [Description(
            "Draws a layout (or a part of it) to a PNG and returns the picture as an image, as the app's canvas draws it, on a white ground (colour 7 black, as on paper) or, with background dark, on the canvas's own black ground with colour 7 white, where colours 2 (yellow) and 9 (light grey) read. Size: width or height in pixels (the other follows the part's shape), or dpi for a layout; 1024 pixels wide where none is given. At most 16384 pixels a side. plot_preview true draws what a plot draws instead of what the canvas does: no layer whose plot is off (Defpoints, a layer with plottable false) and no viewport frame on one (the viewport still shows its model space), the colours through the plot style table of the page setup (or plot_style, as plot_pdf takes it: monochrome.ctb, grayscale.ctb, another table, none), on white paper; the size, the part and the lineweights stay the canvas's, so a layout of a viewport whose frame is on Defpoints is the sheet as the PDF will have it. In run_plan a picture is not carried: the step answers its metadata (the size and bytes of the picture), so call render_png alone to see it."
        )]
        public CallToolResult RenderPng(
            [Description(
                "The part to draw, [minX, minY, maxX, maxY] in millimetres; all of the layout where left out."
            )]
                double[] box = null,
            [Description("The layout; model space where left out.")] string layout = null,
            [Description("Width of the picture in pixels.")] int width = 0,
            [Description("Height of the picture in pixels.")] int height = 0,
            [Description(
                "Pixels to an inch of paper for a layout, where width and height are left out; 96 is the default."
            )]
                double dpi = 0.0,
            [Description(BackgroundText)] string background = null,
            [Description(TextText)] JsonElement? text = null,
            [Description(PlotPreviewText)] bool plot_preview = false,
            [Description(PreviewStyleText)] string plot_style = null
        ) => _session.Run("render_png", false, drawing =>
            {
                double[] part = Normalised("box", box);
                RenderOptions.Ground(background);
                string textOption = RenderOptions.TextValue(text);
                string style = PreviewStyle(drawing, plot_preview, plot_style, background);

                if (width < 0 || height < 0 || dpi < 0.0 || double.IsNaN(dpi))
                {
                    throw new ArgumentException("A size is not negative.");
                }

                byte[] png = drawing.RenderPng(
                    new RenderRequest
                    {
                        Layout = Layout(drawing, layout),
                        Box = part,
                        Width = width,
                        Height = height,
                        Dpi = dpi,
                        Background = background,
                        Text = textOption,
                        PlotPreview = plot_preview,
                        PlotStyle = style,
                    }
                );
                return new CallToolResult
                {
                    Content = new List<ContentBlock>
                    {
                        ImageContentBlock.FromBytes(png, "image/png"),
                        new TextContentBlock { Text = PngSize(png) },
                    },
                };
            });

        /// <summary>The size of a PNG as a line of text, read from its header.</summary>
        private static string PngSize(byte[] png)
        {
            int w = png.Length >= 24 ? (png[16] << 24) | (png[17] << 16) | (png[18] << 8) | png[19] : 0;
            int h = png.Length >= 24 ? (png[20] << 24) | (png[21] << 16) | (png[22] << 8) | png[23] : 0;
            return string.Format(CultureInfo.InvariantCulture, "PNG {0} by {1} pixels, {2} bytes.", w, h, png.Length);
        }

        [McpServerTool(
            Name = "run_command",
            ReadOnly = false,
            Destructive = true,
            Idempotent = false,
            OpenWorld = true
        )]
        [Description(
            "Types text on the command line of the drawing as a user would, and returns what the command line wrote: a command and its answers a line at a time, each word of a line one answer, except that a String prompt for text (the text of TEXT, -TEXT and -MTEXT, a description, an attribute value, (getstring T)), a String prompt for a name (-LAYER, -RENAME, SETVAR CLAYER, -VIEW, LAYOUT), or a block-name prompt (-INSERT, -BLOCK, -BEDIT, MINSERT, LEADER Block) takes the rest of the line whole, with its spaces, and an empty line Enter (the text \"LINE 0,0 100,0\" and a new line after it draws a line, and a second new line ends the command; \"TEXT 0,0 2.5 0 Room 101\" and \"TEXT 0,0 2.5 0\\nRoom 101\" both make \"Room 101\" on a drawing file and attached to an app alike, while (getstring) without T ends at a space unless double-quoted as AutoCAD 2021 does), or AutoLISP. It is a script, so the server only allows it when started with --allow-scripts, and never when started with --read-only. On a drawing file a command still waiting for an answer at the end is cancelled; attached to an app it is left waiting (the answer says so, after 10 seconds) and the next run_command answers it."
        )]
        public CommandResult RunCommand([Description("The command line text; a new line is Enter.")] string text)
        {
            _session.RequireScripts("run_command");
            return _session.Run("run_command", true, drawing =>
            {
                if (string.IsNullOrWhiteSpace(text))
                {
                    throw new ArgumentException("Give the command text to type.");
                }

                return new CommandResult { Output = drawing.RunCommand(text) };
            });
        }
    }
}
