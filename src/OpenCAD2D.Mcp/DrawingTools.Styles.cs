using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using ModelContextProtocol.Server;

namespace OpenCAD2D.Mcp
{
    /// <summary>The tools that add table records: text styles, dimension styles and linetypes.</summary>
    internal sealed partial class DrawingTools
    {
        private static readonly string[] NoHandles = Array.Empty<string>();
        private static readonly DxfEntity[] NoEntities = Array.Empty<DxfEntity>();

        /// <summary>Makes the name of a record: one line, no character AutoCAD refuses in a name.</summary>
        internal static string RecordName(string name, string what)
        {
            string trimmed = name?.Trim();

            if (!CadLayerEditor.IsLayerName(trimmed))
            {
                throw new ArgumentException(
                    "A "
                        + what
                        + " needs a name of up to 255 characters without any of < > / \\ \" : ; ? * | = ` , in it."
                );
            }

            return trimmed;
        }

        /// <summary>
        /// Takes the name of a record an object is given, which the drawing has or the tool refuses: as
        /// <see cref="RecordName"/>, but for a | between other letters, as the drawing's own x|zs has, which AutoCAD 2021's
        /// entmake and entmod take.
        /// </summary>
        internal static string UsedName(string name, string what)
        {
            string trimmed = name?.Trim();
            bool inside = trimmed?.Length > 2 && trimmed[0] != '|' && trimmed[trimmed.Length - 1] != '|';
            RecordName(inside ? trimmed.Replace('|', '_') : trimmed, what);
            return trimmed;
        }

        /// <summary>Refuses newlines and other control characters in a single-line DXF string field.</summary>
        private static void CheckSingleLine(string value, string what)
        {
            if (value != null && value.Any(char.IsControl))
            {
                throw new ArgumentException(what + " is on one line with no control characters.");
            }
        }

        [McpServerTool(
            Name = "add_text_style",
            ReadOnly = false,
            Destructive = false,
            Idempotent = false,
            OpenWorld = false
        )]
        [Description(
            "Adds a text style, as STYLE: a name for a font, a width factor and a fixed height. add_text and add_mtext take the name. Refused for a name the drawing has (either case). One undo step."
        )]
        public RecordResult AddTextStyle(
            [Description("The style's name.")] string name,
            [Description(
                "The font file: a shape font as romans.shx or a TrueType font as arial.ttf; txt (the font of Standard) where left out."
            )]
                string font = "txt",
            [Description("How wide the letters are for their height, above 0; 1 where left out.")]
                double width_factor = 1.0,
            [Description("The fixed height of texts in the style, 0 for each text to give its own.")]
                double height = 0.0
        ) => _session.Run("add_text_style", true, drawing =>
            {
                string label = RecordName(name, "text style");

                if (string.IsNullOrWhiteSpace(font))
                {
                    throw new ArgumentException("The font of a text style is a font file such as romans.shx.");
                }

                CheckSingleLine(font, "The font of a text style");

                if (
                    !(width_factor > 0.0)
                    || double.IsInfinity(width_factor)
                    || !(height >= 0.0)
                    || double.IsInfinity(height)
                )
                {
                    throw new ArgumentException("The width factor is above 0 and the height is 0 or more.");
                }

                if (drawing.TextStyles().Any(s => string.Equals(s.Name, label, StringComparison.OrdinalIgnoreCase)))
                {
                    throw new ArgumentException("Text style \"" + label + "\" already exists.");
                }

                var records = new DxfDatabase("AC1027");
                records.TextStyleTable.Add(
                    new DxfTextStyleTableRecord
                    {
                        Name = label,
                        FileName = font.Trim(),
                        XScale = width_factor,
                        TextSize = height,
                    }
                );
                Editing(drawing).Apply(records, NoEntities, null, NoHandles);
                return new RecordResult { Name = label };
            });

        [McpServerTool(
            Name = "add_dimension_style",
            ReadOnly = false,
            Destructive = false,
            Idempotent = false,
            OpenWorld = false
        )]
        [Description(
            "Adds a dimension style, as the Dimension Style Manager's New does from ISO-25: a text style, an overall scale, the height of the words and the size of the arrowheads, and any other dimension variable by the name the library gives it (Dimdec 2, Dimtad 1, Dimexe 1.5; a number, 0 or 1 for a switch). Refused for a name the drawing has. One undo step."
        )]
        public RecordResult AddDimensionStyle(
            [Description("The style's name.")] string name,
            [Description("A text style of the drawing; ISO-25's where left out.")] string text_style = null,
            [Description(
                "The overall scale (DIMSCALE), above 0; 1 where left out. A drawing plotted at 1:50 wants 50."
            )]
                double scale = 1.0,
            [Description("The height of the words (DIMTXT) in millimetres, above 0.")] double text_height = 2.5,
            [Description("The size of the arrowheads (DIMASZ) in millimetres, above 0.")] double arrow_size = 2.5,
            [Description("Other variables as {\"Dimdec\": 2, \"Dimtad\": 1}.")]
                Dictionary<string, double> variables = null
        ) => _session.Run("add_dimension_style", true, drawing =>
            {
                string label = RecordName(name, "dimension style");

                if (label.IndexOf('$') >= 0)
                {
                    throw new ArgumentException("A dimension style needs a name, with no $ in it.");
                }

                if (
                    !(scale > 0.0)
                    || !(text_height > 0.0)
                    || !(arrow_size > 0.0)
                    || double.IsInfinity(scale)
                    || double.IsInfinity(text_height)
                    || double.IsInfinity(arrow_size)
                )
                {
                    throw new ArgumentException("The scale, the text height and the arrow size are above 0.");
                }

                if (
                    drawing.DimensionStyles().Any(s => string.Equals(s.Name, label, StringComparison.OrdinalIgnoreCase))
                )
                {
                    throw new ArgumentException("Dimension style \"" + label + "\" already exists.");
                }

                string textStyle = string.IsNullOrWhiteSpace(text_style) ? null : text_style.Trim();

                if (
                    textStyle != null
                    && !drawing
                        .TextStyles()
                        .Any(s => string.Equals(s.Name, textStyle, StringComparison.OrdinalIgnoreCase))
                )
                {
                    throw new ArgumentException(
                        "The drawing has no text style " + textStyle + ": list_text_styles shows the ones it has."
                    );
                }

                CadMakeArgs args = new CadMakeArgs()
                    .Set("name", label)
                    .Set("text_style", textStyle)
                    .Set("scale", scale)
                    .Set("text_height", text_height)
                    .Set("arrow_size", arrow_size);

                if (variables != null && variables.Count > 0)
                {
                    var varRows = new List<string[]>(variables.Count);

                    foreach (
                        KeyValuePair<string, double> variable in variables.OrderBy(v => v.Key, StringComparer.Ordinal)
                    )
                    {
                        if (double.IsNaN(variable.Value) || double.IsInfinity(variable.Value))
                        {
                            throw new ArgumentException(
                                "The dimension variable " + variable.Key + " is a finite number."
                            );
                        }

                        varRows.Add(new[] { variable.Key, variable.Value.ToString("R", CultureInfo.InvariantCulture) });
                    }

                    args.Set("variables", varRows.ToArray());
                }

                Editing(drawing).Make("add_dim_style", args);
                return new RecordResult { Name = label };
            });

        [McpServerTool(
            Name = "load_linetype",
            ReadOnly = false,
            Destructive = false,
            Idempotent = true,
            OpenWorld = false
        )]
        [Description(
            "Loads a linetype of the built-in set into the drawing, as LINETYPE Load: BORDER, CENTER, DASHDOT, DASHED, DIVIDE, DOT, HIDDEN and PHANTOM each with its 2 and X2, GAS_LINE and the ISO ones; the lengths follow the drawing's units. A linetype the drawing has is left as it is. add_layer and set_properties then take it. One undo step."
        )]
        public RecordResult LoadLinetype([Description("The linetype's name, either case.")] string name) =>
            _session.Run("load_linetype", true, drawing =>
            {
                string wanted = name?.Trim();

                if (string.IsNullOrEmpty(wanted))
                {
                    throw new ArgumentException("A linetype needs a name.");
                }

                CadLinetypeDefinition found = CadLinetypeFile.BuiltIn.FirstOrDefault(d =>
                    string.Equals(d.Name, wanted, StringComparison.OrdinalIgnoreCase)
                );

                if (found == null)
                {
                    throw new ArgumentException(
                        "The built-in linetypes are "
                            + string.Join(
                                ", ",
                                CadLinetypeFile
                                    .BuiltIn.Select(d => d.Name)
                                    .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                                    .ThenBy(n => n, StringComparer.Ordinal)
                            )
                            + "."
                    );
                }

                string known = drawing
                    .Linetypes()
                    .FirstOrDefault(l => string.Equals(l, found.Name, StringComparison.OrdinalIgnoreCase));

                if (known != null)
                {
                    return new RecordResult { Name = known };
                }

                var records = new DxfDatabase("AC1027")
                {
                    Measurement = (DxfMeasurementValue)
                        Convert.ToInt32(drawing.Variable("MEASUREMENT"), CultureInfo.InvariantCulture),
                };
                CadLinetypes.Add(records, found);
                Editing(drawing).Apply(records, NoEntities, null, NoHandles);
                return new RecordResult { Name = found.Name };
            });
    }
}
