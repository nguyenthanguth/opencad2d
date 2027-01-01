using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>The edits of <see cref="CadMake"/> that add and change multileader styles, table styles and dimension styles.</summary>
    public static partial class CadMake
    {
        /// <summary>
        /// Adds a dimension style starting from the default ISO-25 settings (even when the drawing lacks ISO-25), with optional
        /// text style, overall scale, text height, arrow size and dimension variable overrides. One undo step.
        /// </summary>
        private static IReadOnlyList<string> AddDimStyle(CadDocument document, CadMakeArgs args)
        {
            string label = Required(args, "name");

            if (!CadLayerEditor.IsLayerName(label) || label.IndexOf('$') >= 0)
            {
                throw new ArgumentException("A dimension style needs a name, with no $ in it.");
            }

            if (document.Database.DimStyleTable.Has(label))
            {
                throw new ArgumentException("Dimension style \"" + label + "\" already exists.");
            }

            double scale = args.Number("scale") ?? 1.0;
            double textHeight = args.Number("text_height") ?? 2.5;
            double arrowSize = args.Number("arrow_size") ?? 2.5;

            if (
                !(scale > 0.0)
                || !(textHeight > 0.0)
                || !(arrowSize > 0.0)
                || double.IsInfinity(scale)
                || double.IsInfinity(textHeight)
                || double.IsInfinity(arrowSize)
            )
            {
                throw new ArgumentException("The scale, the text height and the arrow size are above 0.");
            }

            string textStyle = args.Text("text_style");
            textStyle = string.IsNullOrWhiteSpace(textStyle) ? null : textStyle.Trim();

            if (textStyle != null && !document.Database.TextStyleTable.Has(textStyle))
            {
                throw new ArgumentException(
                    "The drawing has no text style " + textStyle + ": list_text_styles shows the ones it has."
                );
            }

            var template = new DxfDatabase("AC1027");
            SortedDictionary<string, object> values = CadDimStyleEditor.Read(template.DimStyleTable["ISO-25"]);

            if (textStyle != null)
            {
                values["Dimtxsty"] = document.Database.TextStyleTable[textStyle].Name;
            }

            values["Dimscale"] = scale;
            values["Dimtxt"] = textHeight;
            values["Dimasz"] = arrowSize;

            var known = new HashSet<string>(CadDimStyleEditor.VariableNames, StringComparer.Ordinal);

            foreach (string[] row in args.Rows("variables"))
            {
                if (row.Length != 2)
                {
                    throw new ArgumentException("A dimension variable entry is a name and a number.");
                }

                string varName = row[0];

                if (!known.Contains(varName))
                {
                    throw new ArgumentException(
                        varName + " is no dimension variable: give a name such as Dimdec, Dimtad or Dimexe."
                    );
                }

                if (
                    !double.TryParse(row[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double varValue)
                    || double.IsNaN(varValue)
                    || double.IsInfinity(varValue)
                )
                {
                    throw new ArgumentException("The dimension variable " + varName + " is a finite number.");
                }

                if (string.Equals(varName, "Dimtxt", StringComparison.Ordinal) && !(varValue > 0.0))
                {
                    throw new ArgumentException("The dimension variable Dimtxt is above 0.");
                }

                if (
                    (
                        string.Equals(varName, "Dimscale", StringComparison.Ordinal)
                        || string.Equals(varName, "Dimasz", StringComparison.Ordinal)
                    )
                    && varValue < 0.0
                )
                {
                    throw new ArgumentException("The dimension variable " + varName + " is 0 or more.");
                }

                values[varName] = BoxDimVariable(varName, varValue);
            }

            var added = new CadEditRecord(CadEditRecordKind.TableChanged, null, "Dimension style", null, label); // not translated: the name of an edit, read by programs
            Check(document.ApplyEdit(Step, new[] { added }, s =>
                {
                    var style = new DxfDimStyleTableRecord { Name = label };
                    s.Database.DimStyleTable.Add(style);
                    CadDimStyleEditor.Write(s.Database, style, values);

                    // Only a leader or a tolerance that already named the style reads it now.
                    added.Redrawn = CadDimStyleEditor.ReadersOf(s.Document, label, added.Property);
                }));
            return new[] { label };
        }

        private static object BoxDimVariable(string name, double value)
        {
            Type kind = typeof(DxfDimStyleTableRecord)
                .GetProperty(name, BindingFlags.Public | BindingFlags.Instance)
                ?.PropertyType
                ?? throw new ArgumentException(name + " is no dimension variable.");

            if (kind.IsEnum)
            {
                double rounded = Math.Round(value);

                if (rounded < int.MinValue || rounded > int.MaxValue)
                {
                    throw new ArgumentException("The value for dimension variable " + name + " is out of range.");
                }

                int raw = (int)rounded;

                if (!Enum.IsDefined(kind, raw))
                {
                    throw new ArgumentException(
                        "The value "
                            + raw.ToString(CultureInfo.InvariantCulture)
                            + " is not valid for dimension variable "
                            + name
                            + "."
                    );
                }

                return Enum.ToObject(kind, raw);
            }

            if (kind == typeof(bool))
            {
                return value != 0.0;
            }

            if (kind == typeof(double))
            {
                return value;
            }

            if (kind == typeof(float))
            {
                if (Math.Abs(value) > float.MaxValue)
                {
                    throw new ArgumentException("The value for dimension variable " + name + " is out of range.");
                }

                return (float)value;
            }

            if (kind == typeof(int) || kind == typeof(short) || kind == typeof(byte))
            {
                double rounded = Math.Round(value);
                double min =
                    kind == typeof(int) ? int.MinValue
                    : kind == typeof(short) ? short.MinValue
                    : byte.MinValue;
                double max =
                    kind == typeof(int) ? int.MaxValue
                    : kind == typeof(short) ? short.MaxValue
                    : byte.MaxValue;

                if (rounded < min || rounded > max)
                {
                    throw new ArgumentException(
                        "The value for dimension variable "
                            + name
                            + " is between "
                            + min.ToString("0", CultureInfo.InvariantCulture)
                            + " and "
                            + max.ToString("0", CultureInfo.InvariantCulture)
                            + "."
                    );
                }

                return Convert.ChangeType(rounded, kind, CultureInfo.InvariantCulture);
            }

            throw new ArgumentException(
                "The dimension variable " + name + " is not a number: give it through its own tool."
            );
        }

        /// <summary>
        /// Adds a multileader style, as New of the Multileader Style Manager does and then OK of its Modify dialog: a copy of the
        /// style <c>from</c> (the current style where left out) with the settings given. One undo step.
        /// </summary>
        private static IReadOnlyList<string> AddMLeaderStyle(CadDocument document, CadMakeArgs args)
        {
            string name = Required(args, "name");
            Known(
                args.Text("from"),
                CadMLeaderStyleEditor.Find(document.Database, args.Text("from") ?? string.Empty) != null,
                "multileader"
            );
            return InOneStep(document, "MLEADERSTYLE", () =>
            {
                Check(CadMLeaderStyleEditor.Add(document, name, args.Text("from")));
                ChangeMLeaderStyle(document, name, args);
                return One(null, name.Trim());
            });
        }

        /// <summary>Changes the multileader style <c>name</c>: only the settings given, as Modify of the manager does. One undo step.</summary>
        private static IReadOnlyList<string> SetMLeaderStyle(CadDocument document, CadMakeArgs args)
        {
            string name = Required(args, "name");
            DxfMLeaderStyle found = CadMLeaderStyleEditor.Find(document.Database, name)
                ?? throw new InvalidOperationException("The drawing has no multileader style \"" + name + "\"."); // not translated: what the MCP server and Remote read

            if (
                !HasAnySetting(
                    args,
                    "text_style",
                    "text_height",
                    "arrow",
                    "arrow_size",
                    "landing_gap",
                    "landing_length",
                    "landing",
                    "scale",
                    "annotative"
                )
            )
            {
                throw new ArgumentException(
                    "Give a setting to change: text_style, text_height, arrow, arrow_size, landing_gap, landing_length, landing, scale or annotative."
                );
            }

            return InOneStep(document, "MLEADERSTYLE", () =>
            {
                ChangeMLeaderStyle(document, found.Name, args);
                return One(null, found.Name);
            });
        }

        private static void ChangeMLeaderStyle(CadDocument document, string name, CadMakeArgs args)
        {
            DxfMLeaderStyle style = CadMLeaderStyleEditor.Find(document.Database, name);
            CadMLeaderStyleSettings settings = CadMLeaderStyleSettings.Of(style);
            string textStyle = args.Text("text_style");
            string arrow = args.Text("arrow");

            if (textStyle != null)
            {
                if (string.IsNullOrWhiteSpace(textStyle))
                {
                    throw new ArgumentException("A text style needs a name.");
                }

                settings.TextStyle = textStyle.Trim();
            }

            if (arrow != null)
            {
                string trimmedArrow = arrow.Trim();
                settings.Arrowhead = CadArrowheads.Names.FirstOrDefault(n =>
                    string.Equals(n, trimmedArrow, StringComparison.OrdinalIgnoreCase)
                ) ?? throw new ArgumentException("The arrowheads are " + string.Join(", ", CadArrowheads.Names) + ".");
            }

            settings.TextHeight = Above(args, "text_height") ?? settings.TextHeight;
            settings.ArrowSize = NotBelow(args, "arrow_size") ?? settings.ArrowSize;
            settings.LandingGap = NotBelow(args, "landing_gap") ?? settings.LandingGap;
            double? length = NotBelow(args, "landing_length");

            if (length.HasValue)
            {
                settings.LandingDistance = length.Value;
                settings.SetLandingDistance = true;
            }

            if (args.Values.TryGetValue("landing", out object landing) && landing is bool include)
            {
                settings.IncludeLanding = include;
            }

            double? scale = Above(args, "scale");
            bool? annotative =
                args.Values.TryGetValue("annotative", out object kind) && kind is bool flag ? flag : (bool?)null;

            if (scale.HasValue && annotative == true)
            {
                throw new ArgumentException(
                    "A multileader style has a scale or is annotative, which takes its scale from the annotation scale."
                );
            }

            if (scale.HasValue)
            {
                settings.Scale = scale.Value;
                settings.Annotative = false;
            }
            else if (annotative.HasValue)
            {
                // annotative=false alone makes a fixed style again, at the scale it holds.
                settings.Annotative = annotative.Value;
            }

            Check(CadMLeaderStyleEditor.Apply(document, name, settings));
        }

        /// <summary>
        /// Adds a table style, as New of the Table Style dialog does and then OK of its Modify dialog: a copy of the style
        /// <c>from</c> (AutoCAD's Standard where left out) with the settings given. One undo step.
        /// </summary>
        private static IReadOnlyList<string> AddTableStyle(CadDocument document, CadMakeArgs args)
        {
            string name = Required(args, "name");
            Known(
                args.Text("from"),
                CadTableStyleEditor.Find(document.Database, args.Text("from") ?? string.Empty) != null,
                "table"
            );
            return InOneStep(document, "TABLESTYLE", () =>
            {
                Check(CadTableStyleEditor.Add(document, name, args.Text("from")));
                ChangeTableStyle(document, name, args);
                return One(null, name.Trim());
            });
        }

        /// <summary>Changes the table style <c>name</c>: only the settings given, as Modify of the dialog does. One undo step.</summary>
        private static IReadOnlyList<string> SetTableStyle(CadDocument document, CadMakeArgs args)
        {
            string name = Required(args, "name");
            DxfTableStyle found = CadTableStyleEditor.Find(document.Database, name)
                ?? throw new InvalidOperationException("The drawing has no table style \"" + name + "\"."); // not translated: what the MCP server and Remote read

            if (
                !HasAnySetting(
                    args,
                    "text_style",
                    "title_height",
                    "header_height",
                    "data_height",
                    "horizontal_margin",
                    "vertical_margin",
                    "description"
                )
            )
            {
                throw new ArgumentException(
                    "Give a setting to change: text_style, title_height, header_height, data_height, horizontal_margin, vertical_margin or description."
                );
            }

            return InOneStep(document, "TABLESTYLE", () =>
            {
                ChangeTableStyle(document, found.Name, args);
                return One(null, found.Name);
            });
        }

        private static void ChangeTableStyle(CadDocument document, string name, CadMakeArgs args)
        {
            CadTableStyleSettings settings = CadTableStyleSettings.Of(
                CadTableStyleEditor.Find(document.Database, name)
            );
            string textStyle = args.Text("text_style");
            string description = args.Text("description");

            if (description != null)
            {
                if (description.Any(char.IsControl))
                {
                    throw new ArgumentException(
                        "The description of a table style is on one line with no control characters."
                    );
                }

                settings.Description = description;
            }

            settings.HorizontalMargin = NotBelow(args, "horizontal_margin") ?? settings.HorizontalMargin;
            settings.VerticalMargin = NotBelow(args, "vertical_margin") ?? settings.VerticalMargin;
            settings.Title.TextHeight = Above(args, "title_height") ?? settings.Title.TextHeight;
            settings.Header.TextHeight = Above(args, "header_height") ?? settings.Header.TextHeight;
            settings.Data.TextHeight = Above(args, "data_height") ?? settings.Data.TextHeight;

            if (textStyle != null)
            {
                if (string.IsNullOrWhiteSpace(textStyle))
                {
                    throw new ArgumentException("A text style needs a name.");
                }

                string trimmedTextStyle = textStyle.Trim();

                foreach (DxfRowType kind in CadTableStyleSettings.Kinds)
                {
                    settings.Cell(kind).TextStyle = trimmedTextStyle;
                }
            }

            Check(CadTableStyleEditor.Apply(document, name, settings));
        }

        private static bool HasAnySetting(CadMakeArgs args, params string[] keys) =>
            keys.Any(k => args.Values.ContainsKey(k));

        /// <summary>
        /// Refuses a style to start from that the drawing lacks, as a name typed wrong; Standard is the one a drawing may lack, which
        /// a new style then starts from as the default it is.
        /// </summary>
        private static void Known(string from, bool found, string kind)
        {
            if (from == null)
            {
                return;
            }

            if (string.IsNullOrWhiteSpace(from))
            {
                throw new ArgumentException("A " + kind + " style to start from needs a name.");
            }

            if (!found && !string.Equals(from.Trim(), "Standard", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    "The drawing has no " + kind + " style \"" + from.Trim() + "\" to start from." // not translated: what the MCP server and Remote read
                );
            }
        }

        /// <summary>A number argument above nought; null where it is not given.</summary>
        private static double? Above(CadMakeArgs args, string name)
        {
            double? value = args.Number(name);

            if (value.HasValue && (!(value.Value > 0.0) || double.IsInfinity(value.Value)))
            {
                throw new ArgumentException(
                    name + " is a number above nought, not " + value.Value.ToString(CultureInfo.InvariantCulture) + "."
                );
            }

            return value;
        }

        /// <summary>A number argument of nought or more; null where it is not given.</summary>
        private static double? NotBelow(CadMakeArgs args, string name)
        {
            double? value = args.Number(name);

            if (value.HasValue && (!(value.Value >= 0.0) || double.IsInfinity(value.Value)))
            {
                throw new ArgumentException(
                    name
                        + " is a number of nought or more, not "
                        + value.Value.ToString(CultureInfo.InvariantCulture)
                        + "."
                );
            }

            return value;
        }

        /// <summary>Runs edits as one undo step; a refusal part way takes back what was made, as the caller's own edits stay.</summary>
        internal static IReadOnlyList<string> InOneStep(
            CadDocument document,
            string name,
            Func<IReadOnlyList<string>> work
        )
        {
            bool own = !document.IsInGroup;
            CadGroupMark mark = own ? null : document.MarkGroup();
            document.BeginGroup(name);

            try
            {
                IReadOnlyList<string> made = work();
                document.EndGroup();
                return made;
            }
            catch
            {
                if (own)
                {
                    if (document.IsInGroup)
                    {
                        document.CancelGroup();
                    }
                }
                else
                {
                    document.BackTo(mark);

                    if (document.IsInGroup)
                    {
                        document.EndGroup();
                    }
                }

                throw;
            }
        }
    }
}
