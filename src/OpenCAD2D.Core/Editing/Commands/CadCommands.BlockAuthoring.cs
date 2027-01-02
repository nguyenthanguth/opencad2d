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
    /// The authoring commands of the Block Editor, in AutoCAD 2021's words: BPARAMETER adds a parameter (Alignment, Base, Point,
    /// Linear, Polar, XY, Rotation, Flip, Visibility), BACTION an action (Array, Flip, Move, Rotate, Scale, Stretch, Polar stretch)
    /// to the parameter picked, BVSTATE manages the visibility states, BVHIDE and BVSHOW hide and show objects in them. The
    /// evaluation graph they write is the library's (<see cref="DxfBlockTableRecord.AddLinearParameter"/> and the rest).
    /// </summary>
    internal static partial class CadCommands
    {
        private static readonly string[] ParameterKinds =
        {
            "Alignment",
            "Base",
            "pOint",
            "Linear",
            "Polar",
            "Xy",
            "Rotation",
            "Flip",
            "Visibility",
            "looKup",
        };

        private static readonly string[] ActionKinds =
        {
            "Array",
            "Lookup",
            "Flip",
            "Move",
            "Rotate",
            "Scale",
            "sTretch",
            "Polar stretch", // not translated: a keyword
        };

        internal static void AddBlockAuthoringTo(CadCommandRegistry registry)
        {
            registry.Add(new CadCommand("BPARAMETER", BlockParameter));
            registry.Add(new CadCommand("BCPARAMETER", BlockConstraintParameter));
            registry.Add(new CadCommand("-BCPARAMETER", BlockConstraintParameter));
            registry.Add(new CadCommand("BACTION", BlockAction));
            registry.Add(new CadCommand("BVSTATE", BlockVisibilityStates));
            registry.Add(new CadCommand("-BVSTATE", BlockVisibilityStatesTyped));
            registry.Add(new CadCommand("BVHIDE", c => BlockVisibilityObjects(c, false)));
            registry.Add(new CadCommand("BVSHOW", c => BlockVisibilityObjects(c, true)));
            registry.AddVariable(
                CadSystemVariable.Whole(
                    "BVMODE",
                    false,
                    0,
                    1,
                    s => s.Document.ShowHiddenObjects ? 1 : 0,
                    (c, v) => c.Document.ShowHiddenObjects = v == 1
                )
            );
            registry.Add(new CadCommand("BCONSTRUCTION", BlockConstruction));
            registry.Add(new CadCommand("BATTORDER", BlockAttributeOrder));
            registry.Add(new CadCommand("BLOOKUPTABLE", BlockLookupTable));
            registry.Add(new CadCommand("BTABLE", BlockPropertiesTable));
            registry.Add(new CadCommand("BGRIPSET", BlockGripSet));
            registry.Add(new CadCommand("BCYCLEORDER", BlockCycleOrder));
            registry.Add(new CadCommand("BTESTBLOCK", BlockTest));
            registry.Add(new CadCommand("BAUTHORPALETTE", BlockPalette));
            registry.Add(new CadCommand("BAUTHORPALETTECLOSE", BlockPaletteClose));
        }

        /// <summary>BAUTHORPALETTE: the Block Authoring Palettes, the parameters and actions to add to the block, shown by the window.</summary>
        private static IEnumerable<CadPrompt> BlockPalette(CadCommandContext c)
        {
            if (!c.Session.Request("BAUTHORPALETTE", c.Document, new CadAuthoringPaletteRequest(true)))
            {
                c.Write(CadTexts.Get("cmd.block-authoring.the-block-authoring-palettes-are-shown"));
            }

            yield break;
        }

        /// <summary>BAUTHORPALETTECLOSE: closes the Block Authoring Palettes.</summary>
        private static IEnumerable<CadPrompt> BlockPaletteClose(CadCommandContext c)
        {
            c.Session.Request("BAUTHORPALETTE", c.Document, new CadAuthoringPaletteRequest(false));
            yield break;
        }

        /// <summary>
        /// BTESTBLOCK: the block as it stands in the editor, saved or not, put into a copy of the drawing with nothing else in model
        /// space, which the window opens as a drawing of its own, "Test Block Window - DOOR", to try its grips and properties in.
        /// The drawing and the block open are not changed.
        /// </summary>
        private static IEnumerable<CadPrompt> BlockTest(CadCommandContext c)
        {
            CadBlockEditor editor = AuthoringEditor(c);

            if (editor == null)
            {
                yield break;
            }

            DxfDatabase copy = CadDrawingFile.StateOf(c.Database);
            DxfBlockTableRecord block = copy.BlockTable[editor.Name];

            foreach (DxfEntity entity in copy.ModelSpace.ToList())
            {
                entity.Erase();
            }

            copy.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), block));
            string title = CadTexts.Format("cmd.block-authoring.test-block-window", editor.Name);

            if (!c.Session.Request("BTESTBLOCK", c.Document, new CadTestBlockRequest(copy, title)))
            {
                c.Write(CadTexts.Get("cmd.block-authoring.the-test-block-window-is-shown"));
            }
        }

        /// <summary>The Block Editor open on a block, or null with "** BPARAMETER command only allowed in Block Editor. **".</summary>
        private static CadBlockEditor AuthoringEditor(CadCommandContext c)
        {
            CadBlockEditor editor = c.Document.BlockEditor;

            if (editor == null || editor.IsCurrentDrawing)
            {
                c.Write(CadTexts.Format("cmd.block-authoring.command-only-allowed-in-block-editor", c.Command.Name));
                return null;
            }

            return editor;
        }

        // ----- BPARAMETER -----

        /// <summary>What a parameter is given before its points are asked: the options of its first prompt.</summary>
        private sealed class ParameterOptions
        {
            public string Name;
            public readonly string[] Labels = new string[2];
            public readonly string[] Descriptions = new string[2];
            public readonly DxfBlockParameterValueSet[] Sets = new DxfBlockParameterValueSet[2];
            public readonly bool[] SetGiven = new bool[2];
            public bool? Chain;
            public bool? Palette;
            public bool Midpoint;
            public double? BaseAngle;
            public int Grips;
        }

        /// <summary>The properties a kind of parameter gives and what AutoCAD's prompts call them: "distance", or "horizontal" and "vertical".</summary>
        private static string[] PropertiesOf(string kind)
        {
            switch (kind)
            {
                case "Linear":
                    return new[] { "distance" };
                case "Polar":
                    return new[] { "distance", "angle" };
                case "Xy":
                    return new[] { "horizontal distance", "vertical distance" }; // not translated: a name written into the drawing
                case "Rotation":
                    return new[] { "rotation" };
                case "pOint":
                    return new[] { "position" };
                case "Flip":
                    return new[] { "Flip" };
                case "Visibility":
                    return new[] { "visibility" };
                case "looKup":
                    return new[] { "lookup" };
                default:
                    return new string[0];
            }
        }

        // "Enter distance value set type": a sentence for each property AutoCAD names, and one with the name as a value.
        private static string ValueSetType(string property)
        {
            switch (property)
            {
                case "distance":
                    return CadTexts.Get("cmd.block-authoring.distance-value-set-type");
                case "angle":
                    return CadTexts.Get("cmd.block-authoring.angle-value-set-type");
                case "horizontal":
                    return CadTexts.Get("cmd.block-authoring.horizontal-value-set-type");
                case "vertical":
                    return CadTexts.Get("cmd.block-authoring.vertical-value-set-type");
                default:
                    return CadTexts.Format("cmd.block-authoring.value-set-type", property);
            }
        }

        /// <summary>The word a label starts from before its number: Distance1, Angle1, Position1.</summary>
        private static string[] LabelWords(string kind)
        {
            switch (kind)
            {
                case "Linear":
                    return new[] { "Distance" };
                case "Polar":
                    return new[] { "Distance", "Angle" };
                case "Xy":
                    return new[] { "Horizontal", "Vertical" };
                case "Rotation":
                    return new[] { "Angle" };
                case "pOint":
                    return new[] { "Position" };
                case "Flip":
                    return new[] { "Flip state" }; // not translated: a name written into the drawing
                case "Visibility":
                    return new[] { "Visibility" };
                case "looKup":
                    return new[] { "Lookup" };
                default:
                    return new string[0];
            }
        }

        /// <summary>The element name the library gives next of a kind: Linear, then Linear1.</summary>
        private static string ElementNameOf(string kind)
        {
            switch (kind)
            {
                case "pOint":
                    return "Point";
                case "Xy":
                    return "XY";
                case "Visibility":
                    return "Visibility State"; // not translated: a name written into the drawing
                case "Base":
                    return "Base Point"; // not translated: a name written into the drawing
                case "looKup":
                    return "Lookup";
                default:
                    return kind;
            }
        }

        private static string FreeElementName(DxfBlockTableRecord block, string word)
        {
            var taken = new HashSet<string>(
                DxfBlockAuthoring.Elements(block).Select(e => e.Name),
                StringComparer.OrdinalIgnoreCase
            );
            string free = word;

            for (int i = 1; taken.Contains(free); i++)
            {
                free = word + i.ToString(CultureInfo.InvariantCulture);
            }

            return free;
        }

        /// <summary>BPARAMETER: "Enter parameter type [...] &lt;Linear&gt;:", then the prompts of the kind chosen.</summary>
        private static IEnumerable<CadPrompt> BlockParameter(CadCommandContext c)
        {
            CadBlockEditor editor = AuthoringEditor(c);

            if (editor == null)
            {
                yield break;
            }

            int last = (int)c.Remembered("BPARAMETER.kind", 3.0);
            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.block-authoring.enter-parameter-type"),
                ParameterKinds,
                ParameterKinds[last]
            );

            string kind =
                c.Input.IsNone ? ParameterKinds[last]
                : c.Input.Kind == CadInputKind.Keyword ? c.Input.Text
                : null;

            if (kind == null)
            {
                yield break;
            }

            c.Remember("BPARAMETER.kind", Array.IndexOf(ParameterKinds, kind));

            switch (kind)
            {
                case "Linear":
                case "Polar":
                    foreach (CadPrompt prompt in TwoPointParameter(c, editor, kind))
                    {
                        yield return prompt;
                    }

                    break;
                case "Xy":
                    foreach (CadPrompt prompt in TwoPointParameter(c, editor, kind))
                    {
                        yield return prompt;
                    }

                    break;
                case "Rotation":
                    foreach (CadPrompt prompt in RotationParameter(c, editor))
                    {
                        yield return prompt;
                    }

                    break;
                case "Flip":
                    foreach (CadPrompt prompt in FlipParameter(c, editor))
                    {
                        yield return prompt;
                    }

                    break;
                case "pOint":
                case "Visibility":
                case "Base":
                    foreach (CadPrompt prompt in OnePointParameter(c, editor, kind))
                    {
                        yield return prompt;
                    }

                    break;
                case "Alignment":
                    foreach (CadPrompt prompt in AlignmentParameter(c, editor))
                    {
                        yield return prompt;
                    }

                    break;
                default:
                    foreach (CadPrompt prompt in LookupParameter(c, editor))
                    {
                        yield return prompt;
                    }

                    break;
            }
        }

        /// <summary>
        /// The options of a parameter's first prompt, each asked in turn and the first prompt asked again: Name, Label, Chain,
        /// Description, Palette and Value set, as AutoCAD 2021 words them. Yields the prompts of one option; the caller asks the
        /// first prompt again afterwards.
        /// </summary>
        private static IEnumerable<CadPrompt> ParameterOption(
            CadCommandContext c,
            DxfBlockTableRecord block,
            string kind,
            ParameterOptions options,
            string option
        )
        {
            string[] properties = PropertiesOf(kind);
            string[] words = LabelWords(kind);

            switch (option)
            {
                case "Name":
                {
                    string free = FreeElementName(block, ElementNameOf(kind));
                    yield return CadPrompt.ForString(
                        CadTexts.Get("cmd.block-authoring.enter-parameter-name"),
                        options.Name ?? free
                    );

                    if (!c.Input.IsNone && c.Input.Text != null)
                    {
                        string typed = c.Input.Text.Trim();

                        if (
                            DxfBlockAuthoring
                                .Elements(block)
                                .Any(e => string.Equals(e.Name, typed, StringComparison.OrdinalIgnoreCase))
                        )
                        {
                            c.Write(CadTexts.Get("cmd.block-authoring.a-parameter-with-that-name-already"));
                        }
                        else
                        {
                            options.Name = typed;
                        }
                    }

                    break;
                }

                case "Label":
                    for (int i = 0; i < properties.Length; i++)
                    {
                        string now = options.Labels[i] ?? CadBlockAuthoring.FreeLabel(block, words[i]);
                        yield return CadPrompt.ForString(
                            CadTexts.Format("cmd.block-authoring.enter-property-label", properties[i]),
                            now
                        );

                        if (!c.Input.IsNone && c.Input.Text != null)
                        {
                            string typed = c.Input.Text.Trim();

                            if (
                                DxfBlockAuthoring
                                    .Elements(block)
                                    .Any(e =>
                                        e.Labels.Any(l => string.Equals(l, typed, StringComparison.OrdinalIgnoreCase))
                                    )
                            )
                            {
                                c.Write(CadTexts.Get("cmd.block-authoring.a-property-with-that-label-already"));
                            }
                            else
                            {
                                options.Labels[i] = typed;
                            }
                        }
                    }

                    break;
                case "Description":
                    for (int i = 0; i < properties.Length; i++)
                    {
                        yield return CadPrompt
                            .ForString(
                                properties.Length > 1
                                    ? CadTexts.Format("cmd.block-authoring.enter-property-description", properties[i])
                                    : CadTexts.Get("cmd.block-authoring.enter-one-property-description")
                            )
                            .AllowingSpaces();

                        if (c.Input.Text != null)
                        {
                            options.Descriptions[i] = c.Input.Text.Trim();
                        }
                    }

                    break;
                case "Chain":
                    yield return CadPrompt.ForKeyword(
                        CadTexts.Get("cmd.block-authoring.evaluate-associated-actions-when-parameter-is"),
                        new[] { "Yes", "No" },
                        options.Chain == true ? "Yes" : "No"
                    );
                    options.Chain = c.Input.IsNone ? options.Chain : c.Input.Is("Yes");
                    break;
                case "Palette":
                    yield return CadPrompt.ForKeyword(
                        CadTexts.Get("cmd.block-authoring.display-property-in-properties-palette"),
                        new[] { "Yes", "No" },
                        options.Palette == false ? "No" : "Yes"
                    );
                    options.Palette = c.Input.IsNone ? options.Palette : c.Input.Is("Yes");
                    break;
                case "Base":
                    yield return CadPrompt.ForKeyword(
                        CadTexts.Get("cmd.block-authoring.enter-base-location"),
                        new[] { "Startpoint", "Midpoint" },
                        options.Midpoint ? "Midpoint" : "Startpoint"
                    );
                    options.Midpoint = c.Input.IsNone ? options.Midpoint : c.Input.Is("Midpoint");
                    break;
                case "Value set":
                    for (int i = 0; i < properties.Length; i++)
                    {
                        bool angle = properties[i] == "angle" || properties[i] == "rotation";

                        if (kind == "Linear" || kind == "Xy" || kind == "Polar" || kind == "Rotation")
                        {
                            foreach (CadPrompt prompt in ValueSetPrompts(c, properties[i], angle, options, i))
                            {
                                yield return prompt;
                            }
                        }
                    }

                    break;
            }
        }

        /// <summary>
        /// The value set of a property: "Enter distance value set type [None/List/Increment] &lt;None&gt;:", then the list of values
        /// or the increment with its minimum and maximum; angles are asked and given in degrees.
        /// </summary>
        private static IEnumerable<CadPrompt> ValueSetPrompts(
            CadCommandContext c,
            string property,
            bool angle,
            ParameterOptions options,
            int index
        )
        {
            yield return CadPrompt.ForKeyword(
                // AutoCAD names an XY parameter's by their direction alone: "Enter horizontal value set type".
                ValueSetType(property == "rotation" ? "angle" : property.Replace(" distance", string.Empty)),
                new[] { "None", "List", "Increment" },
                "None"
            );

            string type = c.Input.IsNone ? "None" : c.Input.Text;

            if (type == "List")
            {
                yield return CadPrompt.ForString(
                    angle
                        ? CadTexts.Get("cmd.block-authoring.enter-list-of-angle-values")
                        : CadTexts.Get("cmd.block-authoring.enter-list-of-distance-values")
                );
                var values = new List<double>();

                foreach (
                    string part in (c.Input.Text ?? string.Empty).Split(
                        new[] { ',' },
                        StringSplitOptions.RemoveEmptyEntries
                    )
                )
                {
                    if (
                        !double.TryParse(
                            part.Trim(),
                            NumberStyles.Float,
                            CultureInfo.InvariantCulture,
                            out double value
                        )
                        || double.IsNaN(value)
                        || double.IsInfinity(value)
                        || value < 0.0
                    )
                    {
                        c.Write(CadTexts.Get("cmd.block-authoring.requires-numeric-nonzero-value"));
                        values.Clear();
                        break;
                    }

                    values.Add(angle ? value * Math.PI / 180.0 : value);
                }

                options.Sets[index] = values.Count == 0 ? null : DxfBlockParameterValueSet.List(values);
                options.SetGiven[index] = true;
            }
            else if (type == "Increment")
            {
                yield return CadPrompt.ForDistance(
                    angle
                        ? CadTexts.Get("cmd.block-authoring.enter-angle-increment")
                        : CadTexts.Get("cmd.block-authoring.enter-distance-increment")
                );
                double increment = c.Input.Number;
                yield return CadPrompt.ForDistance(
                    angle
                        ? CadTexts.Get("cmd.block-authoring.enter-minimum-angle")
                        : CadTexts.Get("cmd.block-authoring.enter-minimum-distance")
                );
                double minimum = c.Input.Number;
                yield return CadPrompt.ForDistance(
                    angle
                        ? CadTexts.Get("cmd.block-authoring.enter-maximum-angle")
                        : CadTexts.Get("cmd.block-authoring.enter-maximum-distance")
                );
                double maximum = c.Input.Number;

                if (angle)
                {
                    increment *= Math.PI / 180.0;
                    minimum *= Math.PI / 180.0;
                    maximum *= Math.PI / 180.0;
                }

                if (
                    double.IsNaN(increment)
                    || double.IsInfinity(increment)
                    || double.IsNaN(minimum)
                    || double.IsInfinity(minimum)
                    || double.IsNaN(maximum)
                    || double.IsInfinity(maximum)
                    || !(increment > 0.0)
                    || !(maximum > minimum)
                    || minimum < 0.0
                )
                {
                    c.Write(CadTexts.Get("cmd.block-authoring.requires-numeric-nonzero-value"));
                    options.Sets[index] = null;
                }
                else
                {
                    options.Sets[index] = DxfBlockParameterValueSet.Increments(minimum, maximum, increment);
                }

                options.SetGiven[index] = true;
            }
            else
            {
                options.Sets[index] = null;
                options.SetGiven[index] = true;
            }
        }

        /// <summary>The first point of a parameter: "Specify start point or [Name/Label/Chain/Description/Palette/Value set]:", the options asked until a point is given; null where it is cancelled.</summary>
        private static IEnumerable<CadPrompt> FirstPoint(
            CadCommandContext c,
            DxfBlockTableRecord block,
            string kind,
            string message,
            string[] keywords,
            ParameterOptions options,
            Action<GeoPoint2?> got
        )
        {
            while (true)
            {
                yield return CadPrompt.ForPoint(message, null, keywords);

                if (c.Input.IsPoint)
                {
                    got(c.Input.Point);
                    yield break;
                }

                string option = c.Input.Kind == CadInputKind.Keyword ? c.Input.Text : null;

                if (option == null)
                {
                    got(null);
                    yield break;
                }

                foreach (CadPrompt prompt in ParameterOption(c, block, kind, options, option))
                {
                    yield return prompt;
                }
            }
        }

        /// <summary>Linear, Polar and XY: the start point, the endpoint and where the label stands.</summary>
        private static IEnumerable<CadPrompt> TwoPointParameter(CadCommandContext c, CadBlockEditor editor, string kind)
        {
            DxfBlockTableRecord block = editor.Space.Block;
            var options = new ParameterOptions();
            GeoPoint2? start = null;
            string message =
                kind == "Linear"
                    ? CadTexts.Get("cmd.common.specify-start-point")
                    : CadTexts.Get("cmd.common.specify-base-point");
            // Base is where a linear parameter's distance is measured from.
            string[] keywords =
                kind == "Linear"
                    ? new[] { "Name", "Label", "Chain", "Description", "Base", "Palette", "Value set" }
                    : new[] { "Name", "Label", "Chain", "Description", "Palette", "Value set" };

            foreach (CadPrompt prompt in FirstPoint(c, block, kind, message, keywords, options, p => start = p))
            {
                yield return prompt;
            }

            if (!start.HasValue)
            {
                yield break;
            }

            GeoPoint2 end;
            double tol = c.Session.Tolerance.EqualPoint;

            while (true)
            {
                yield return CadPrompt.ForPoint(CadTexts.Get("cmd.block-authoring.specify-endpoint"), start);

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                end = c.Input.Point;

                if (kind == "Xy")
                {
                    if (Math.Abs(end.X - start.Value.X) <= tol || Math.Abs(end.Y - start.Value.Y) <= tol)
                    {
                        c.Write(CadTexts.Get("cmd.block-authoring.points-must-be-distinct-in-both"));
                        continue;
                    }
                }
                else if ((end - start.Value).Length <= tol)
                {
                    c.Write(CadTexts.Get("cmd.common.value-nonzero"));
                    continue;
                }

                break;
            }

            yield return CadPrompt.ForPoint(CadTexts.Get("cmd.block-authoring.specify-label-location"), start);
            GeoPoint2? label = c.Input.IsPoint ? c.Input.Point : (GeoPoint2?)null;
            yield return GripsPrompt(kind);
            options.Grips = c.Input.IsNone
                ? StandardGrips(kind)
                : int.Parse(c.Input.Text, CultureInfo.InvariantCulture);
            AddTwoPoint(c, editor, kind, options, start.Value, end, label);
        }

        private static void AddTwoPoint(
            CadCommandContext c,
            CadBlockEditor editor,
            string kind,
            ParameterOptions options,
            GeoPoint2 start,
            GeoPoint2 end,
            GeoPoint2? label
        )
        {
            string blockName = editor.Name;
            double z = editor.Space.Block.Origin.Z;
            var a = new GeoPoint3(start.X, start.Y, z);
            var b = new GeoPoint3(end.X, end.Y, z);
            double dx = end.X - start.X,
                dy = end.Y - start.Y;
            double length = Math.Sqrt(dx * dx + dy * dy);

            // The label stands off the line to its left looking from the start to the end, by the distance the point given is off it.
            double offset = -0.1 * length;

            if (label.HasValue && length > 0.0)
            {
                offset = ((label.Value.X - start.X) * -dy + (label.Value.Y - start.Y) * dx) / length;
            }

            c.Apply(
                new[] { new CadEditRecord(CadEditRecordKind.TableChanged, null, kind + " parameter", null, null) }, // not translated: the name of an edit, read by programs
                s =>
                {
                    DxfBlockTableRecord block = s.Database.BlockTable[blockName];
                    string[] words = LabelWords(kind);
                    string first = options.Labels[0] ?? CadBlockAuthoring.FreeLabel(block, words[0]);
                    string description = options.Descriptions[0] ?? string.Empty;
                    string handle;

                    if (kind == "Linear")
                    {
                        handle = block.AddLinearParameter(first, description, a, b, offset, options.Sets[0]).Handle;
                    }
                    else if (kind == "Polar")
                    {
                        string second = options.Labels[1] ?? CadBlockAuthoring.FreeLabel(block, words[1]);
                        handle = block
                            .AddPolarParameter(
                                first,
                                description,
                                second,
                                options.Descriptions[1] ?? string.Empty,
                                a,
                                b,
                                offset,
                                options.Sets[0],
                                options.Sets[1]
                            )
                            .Handle;
                    }
                    else
                    {
                        string second = options.Labels[1] ?? CadBlockAuthoring.FreeLabel(block, words[1]);
                        handle = block
                            .AddXYParameter(
                                first,
                                description,
                                second,
                                options.Descriptions[1] ?? string.Empty,
                                a,
                                b,
                                options.Sets[0],
                                options.Sets[1]
                            )
                            .Handle;
                    }

                    Finish(
                        block,
                        handle,
                        options,
                        label.HasValue ? new GeoPoint3(label.Value.X, label.Value.Y, z) : (GeoPoint3?)null
                    );
                    GiveGrips(block, handle, kind, options);
                }
            );
        }

        // How many grips AutoCAD 2021's prompt takes where Enter answers it: two of a linear or a polar parameter, one of an
        // XY or a rotation parameter.
        private static int StandardGrips(string kind) => kind == "Xy" || kind == "Rotation" ? 1 : 2;

        /// <summary>"Enter number of grips [0/1/2] &lt;2&gt;:", asked after the label location; XY's starts with "Specify".</summary>
        private static CadPrompt GripsPrompt(string kind) =>
            CadPrompt.ForKeyword(
                kind == "Xy"
                    ? CadTexts.Get("cmd.block-authoring.specify-number-of-grips")
                    : CadTexts.Get("cmd.block-authoring.enter-number-of-grips"),
                DxfDynamicBlockWriter
                    .GripCounts(
                        kind == "Xy" ? DxfBlockElementKind.XY
                        : kind == "Rotation" ? DxfBlockElementKind.Rotation
                        : DxfBlockElementKind.Linear
                    )
                    .Select(n => n.ToString(CultureInfo.InvariantCulture))
                    .ToArray(),
                StandardGrips(kind).ToString(CultureInfo.InvariantCulture)
            );

        // The grips asked for, where the library wrote another number: it writes four of an XY parameter, two of a linear or a
        // polar one and one of a rotation.
        private static void GiveGrips(DxfBlockTableRecord block, string handle, string kind, ParameterOptions options)
        {
            int written =
                kind == "Xy" ? 4
                : kind == "Rotation" ? 1
                : 2;

            if (options.Grips != written && CadBlockAuthoring.Find(block, handle) is DxfBlockElement element)
            {
                DxfDynamicBlockWriter.SetGripCount(element, options.Grips);
            }
        }

        /// <summary>The name, the flags and the label's place of a parameter just written, as its options and its label location gave them.</summary>
        private static void Finish(DxfBlockTableRecord block, string handle, ParameterOptions options, GeoPoint3? label)
        {
            DxfBlockElement element = CadBlockAuthoring.Find(block, handle);

            if (element == null)
            {
                return;
            }

            if (!string.IsNullOrWhiteSpace(options.Name))
            {
                DxfBlockAuthoring.Rename(element, options.Name);
            }

            if (options.Midpoint)
            {
                DxfBlockAuthoring.SetBaseLocation(element, true);
            }

            if (options.BaseAngle.HasValue)
            {
                DxfBlockAuthoring.SetBaseAngle(element, options.BaseAngle.Value);
            }

            if (options.Chain == true)
            {
                DxfBlockAuthoring.SetChainActions(element, true);
            }

            if (options.Palette == false)
            {
                DxfBlockAuthoring.SetShowProperties(element, false);
            }

            if (label.HasValue)
            {
                DxfBlockAuthoring.SetLocation(element, label.Value);
            }
        }

        /// <summary>Rotation: the base point, the radius of the parameter, the default rotation angle and where the label stands.</summary>
        private static IEnumerable<CadPrompt> RotationParameter(CadCommandContext c, CadBlockEditor editor)
        {
            DxfBlockTableRecord block = editor.Space.Block;
            var options = new ParameterOptions();
            GeoPoint2? start = null;

            foreach (
                CadPrompt prompt in FirstPoint(
                    c,
                    block,
                    "Rotation",
                    CadTexts.Get("cmd.common.specify-base-point"),
                    new[] { "Name", "Label", "Chain", "Description", "Palette", "Value set" }, // not translated: a keyword
                    options,
                    p => start = p
                )
            )
            {
                yield return prompt;
            }

            if (!start.HasValue)
            {
                yield break;
            }

            double? radius = null;

            foreach (
                CadPrompt prompt in AskPositiveDistance(
                    c,
                    CadTexts.Get("cmd.block-authoring.specify-radius-of-parameter"),
                    start,
                    v => radius = v
                )
            )
            {
                yield return prompt;
            }

            if (!radius.HasValue)
            {
                yield break;
            }

            double angle;

            while (true)
            {
                yield return CadPrompt.ForAngle(
                    CadTexts.Get("cmd.block-authoring.specify-default-rotation-angle"),
                    start,
                    new[] { "Base angle" },
                    "0"
                );

                if (c.Input.Is("Base angle"))
                {
                    yield return CadPrompt.ForAngle(
                        CadTexts.Get("cmd.block-authoring.specify-base-angle"),
                        start,
                        null,
                        "0"
                    );
                    options.BaseAngle = c.Input.IsNone ? 0.0 : c.Input.Number;
                    continue;
                }

                // The default rotation angle is counted from the base angle.
                angle = (c.Input.IsNone ? 0.0 : c.Input.Number) + (options.BaseAngle ?? 0.0);
                break;
            }

            yield return CadPrompt.ForPoint(CadTexts.Get("cmd.block-authoring.specify-label-location"), start);
            GeoPoint2? label = c.Input.IsPoint ? c.Input.Point : (GeoPoint2?)null;
            yield return GripsPrompt("Rotation");
            options.Grips = c.Input.IsNone
                ? StandardGrips("Rotation")
                : int.Parse(c.Input.Text, CultureInfo.InvariantCulture);
            string blockName = editor.Name;
            double z = block.Origin.Z;
            GeoPoint2 at = start.Value;

            c.Apply(
                new[] { new CadEditRecord(CadEditRecordKind.TableChanged, null, "Rotation parameter", null, null) }, // not translated: the name of an edit, read by programs
                s =>
                {
                    DxfBlockTableRecord target = s.Database.BlockTable[blockName];
                    string name = options.Labels[0] ?? CadBlockAuthoring.FreeLabel(target, "Angle"); // not translated: a label written into the drawing
                    string handle = target
                        .AddRotationParameter(
                            name,
                            options.Descriptions[0] ?? string.Empty,
                            new GeoPoint3(at.X, at.Y, z),
                            radius.Value,
                            angle,
                            options.Sets[0]
                        )
                        .Handle;
                    Finish(
                        target,
                        handle,
                        options,
                        label.HasValue ? new GeoPoint3(label.Value.X, label.Value.Y, z) : (GeoPoint3?)null
                    );
                    GiveGrips(target, handle, "Rotation", options);
                }
            );
        }

        /// <summary>Flip: the base point and the endpoint of the reflection line, and where the label stands.</summary>
        private static IEnumerable<CadPrompt> FlipParameter(CadCommandContext c, CadBlockEditor editor)
        {
            DxfBlockTableRecord block = editor.Space.Block;
            var options = new ParameterOptions();
            GeoPoint2? start = null;

            foreach (
                CadPrompt prompt in FirstPoint(
                    c,
                    block,
                    "Flip",
                    CadTexts.Get("cmd.block-authoring.specify-base-point-of-reflection-line"),
                    new[] { "Name", "Label", "Description", "Palette" },
                    options,
                    p => start = p
                )
            )
            {
                yield return prompt;
            }

            if (!start.HasValue)
            {
                yield break;
            }

            GeoPoint2 end;

            while (true)
            {
                yield return CadPrompt.ForPoint(
                    CadTexts.Get("cmd.block-authoring.specify-endpoint-of-reflection-line"),
                    start
                );

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                end = c.Input.Point;

                if ((end - start.Value).Length <= c.Session.Tolerance.EqualPoint)
                {
                    c.Write(CadTexts.Get("cmd.common.value-nonzero"));
                    continue;
                }

                break;
            }

            yield return CadPrompt.ForPoint(CadTexts.Get("cmd.block-authoring.specify-label-location"), start);
            GeoPoint2? label = c.Input.IsPoint ? c.Input.Point : (GeoPoint2?)null;
            string blockName = editor.Name;
            double z = block.Origin.Z;
            GeoPoint2 at = start.Value;

            c.Apply(
                new[] { new CadEditRecord(CadEditRecordKind.TableChanged, null, "Flip parameter", null, null) }, // not translated: the name of an edit, read by programs
                s =>
                {
                    DxfBlockTableRecord target = s.Database.BlockTable[blockName];
                    string name = options.Labels[0] ?? CadBlockAuthoring.FreeLabel(target, "Flip state"); // not translated: a label written into the drawing
                    string handle = target
                        .AddFlipParameter(
                            name,
                            options.Descriptions[0] ?? string.Empty,
                            new GeoPoint3(at.X, at.Y, z),
                            new GeoPoint3(end.X, end.Y, z)
                        )
                        .Handle;
                    Finish(
                        target,
                        handle,
                        options,
                        label.HasValue ? new GeoPoint3(label.Value.X, label.Value.Y, z) : (GeoPoint3?)null
                    );
                }
            );
        }

        /// <summary>Point, Visibility and Base: the one location of the parameter.</summary>
        private static IEnumerable<CadPrompt> OnePointParameter(CadCommandContext c, CadBlockEditor editor, string kind)
        {
            DxfBlockTableRecord block = editor.Space.Block;
            var options = new ParameterOptions();
            GeoPoint2? at = null;
            string[] keywords =
                kind == "pOint" ? new[] { "Name", "Label", "Chain", "Description", "Palette" }
                : kind == "Visibility" ? new[] { "Name", "Label", "Description", "Palette" }
                : new[] { "Name", "Label", "Description", "Palette" };

            if (kind == "Visibility" && block.GetVisibilityStates().Any())
            {
                c.Write(CadTexts.Get("cmd.block-authoring.visibility-parameter-already-exists-in-block"));
                yield break;
            }

            if (kind == "Base" && DxfBlockAuthoring.Elements(block).Any(e => e.Kind == DxfBlockElementKind.BasePoint))
            {
                c.Write(CadTexts.Get("cmd.block-authoring.base-point-parameter-already-exists-in"));
                yield break;
            }

            foreach (
                CadPrompt prompt in FirstPoint(
                    c,
                    block,
                    kind,
                    CadTexts.Get("cmd.block-authoring.specify-parameter-location"),
                    keywords,
                    options,
                    p => at = p
                )
            )
            {
                yield return prompt;
            }

            if (!at.HasValue)
            {
                yield break;
            }

            GeoPoint2? label = null;

            if (kind == "pOint")
            {
                yield return CadPrompt.ForPoint(CadTexts.Get("cmd.block-authoring.specify-label-location"), at);
                label = c.Input.IsPoint ? c.Input.Point : (GeoPoint2?)null;
            }

            string blockName = editor.Name;
            double z = block.Origin.Z;
            GeoPoint2 where = at.Value;

            c.Apply(
                new[] { new CadEditRecord(CadEditRecordKind.TableChanged, null, kind + " parameter", null, null) }, // not translated: the name of an edit, read by programs
                s =>
                {
                    DxfBlockTableRecord target = s.Database.BlockTable[blockName];
                    var location = new GeoPoint3(where.X, where.Y, z);
                    string handle;

                    if (kind == "pOint")
                    {
                        string name = options.Labels[0] ?? CadBlockAuthoring.FreeLabel(target, "Position"); // not translated: a label written into the drawing
                        handle = target
                            .AddPointParameter(name, options.Descriptions[0] ?? string.Empty, location)
                            .Handle;
                    }
                    else if (kind == "Visibility")
                    {
                        string name = options.Labels[0] ?? CadBlockAuthoring.FreeLabel(target, "Visibility"); // not translated: a label written into the drawing

                        // The first state shows every object of the block, as AutoCAD's VisibilityState0 does.
                        var first = new DxfBlockVisibilityState(
                            "VisibilityState0",
                            target.Where(e => !e.IsErased && !CadConstructionGeometry.Is(e)).ToList()
                        );
                        target.AddVisibilityParameter(
                            name,
                            options.Descriptions[0] ?? string.Empty,
                            location,
                            new[] { first }
                        );
                        handle = DxfBlockAuthoring
                            .Elements(target)
                            .First(e => e.Kind == DxfBlockElementKind.Visibility)
                            .Handle;
                    }
                    else
                    {
                        target.AddBasePointParameter(location);
                        handle = DxfBlockAuthoring
                            .Elements(target)
                            .First(e => e.Kind == DxfBlockElementKind.BasePoint)
                            .Handle;
                    }

                    Finish(
                        target,
                        handle,
                        options,
                        label.HasValue ? new GeoPoint3(label.Value.X, label.Value.Y, z) : (GeoPoint3?)null
                    );
                }
            );
        }

        /// <summary>Alignment: "Specify base point of alignment or [Name]:", then the direction.</summary>
        private static IEnumerable<CadPrompt> AlignmentParameter(CadCommandContext c, CadBlockEditor editor)
        {
            DxfBlockTableRecord block = editor.Space.Block;

            if (DxfBlockAuthoring.Elements(block).Any(e => e.Kind == DxfBlockElementKind.Alignment))
            {
                c.Write(CadTexts.Get("cmd.block-authoring.an-alignment-parameter-exists-in-the"));
                yield break;
            }

            var options = new ParameterOptions();
            GeoPoint2? start = null;

            foreach (
                CadPrompt prompt in FirstPoint(
                    c,
                    block,
                    "Alignment",
                    CadTexts.Get("cmd.block-authoring.specify-base-point-of-alignment"),
                    new[] { "Name" },
                    options,
                    p => start = p
                )
            )
            {
                yield return prompt;
            }

            if (!start.HasValue)
            {
                yield break;
            }

            GeoPoint2 end;

            while (true)
            {
                yield return CadPrompt.ForPoint(CadTexts.Get("cmd.block-authoring.specify-alignment-direction"), start);

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                end = c.Input.Point;

                if ((end - start.Value).Length <= c.Session.Tolerance.EqualPoint)
                {
                    c.Write(CadTexts.Get("cmd.common.value-nonzero"));
                    continue;
                }

                break;
            }

            string blockName = editor.Name;
            double z = block.Origin.Z;
            GeoPoint2 at = start.Value;

            c.Apply(
                new[] { new CadEditRecord(CadEditRecordKind.TableChanged, null, "Alignment parameter", null, null) }, // not translated: the name of an edit, read by programs
                s =>
                {
                    DxfBlockTableRecord target = s.Database.BlockTable[blockName];
                    target.AddAlignmentParameter(new GeoPoint3(at.X, at.Y, z), new GeoPoint3(end.X, end.Y, z));
                    DxfBlockElement element = DxfBlockAuthoring
                        .Elements(target)
                        .First(e => e.Kind == DxfBlockElementKind.Alignment);

                    if (!string.IsNullOrWhiteSpace(options.Name))
                    {
                        DxfBlockAuthoring.Rename(element, options.Name);
                    }
                }
            );
        }

        // ----- BACTION -----

        /// <summary>The words of AutoCAD's refusal of a parameter an action cannot follow.</summary>
        private static string InvalidParameter(string action)
        {
            switch (action)
            {
                case "Rotate":
                    return CadTexts.Get("cmd.block-authoring.invalid-selection-action-requires-a-rotation");
                case "Flip":
                    return CadTexts.Get("cmd.block-authoring.invalid-selection-action-requires-a-flip");
                case "Polar stretch":
                    return CadTexts.Get("cmd.block-authoring.invalid-selection-action-requires-a-polar");
                case "Lookup":
                    return CadTexts.Get("cmd.block-authoring.invalid-selection-action-requires-a-lookup");
                case "Move":
                case "sTretch":
                    return CadTexts.Get("cmd.block-authoring.invalid-selection-action-requires-a-point");
                default:
                    return CadTexts.Get("cmd.block-authoring.invalid-selection-action-requires-a-linear");
            }
        }

        /// <summary>Whether an action of a kind follows a kind of parameter, in AutoCAD: the parameters its refusal lists.</summary>
        private static bool Follows(string action, DxfBlockElementKind parameter)
        {
            switch (action)
            {
                case "Rotate":
                    return parameter == DxfBlockElementKind.Rotation;
                case "Flip":
                    return parameter == DxfBlockElementKind.Flip;
                case "Polar stretch":
                    return parameter == DxfBlockElementKind.Polar;
                case "Lookup":
                    return parameter == DxfBlockElementKind.Lookup;
                case "Move":
                    return parameter == DxfBlockElementKind.Point
                        || parameter == DxfBlockElementKind.Linear
                        || parameter == DxfBlockElementKind.Polar
                        || parameter == DxfBlockElementKind.XY;
                case "sTretch":
                    return parameter == DxfBlockElementKind.Linear
                        || parameter == DxfBlockElementKind.Polar
                        || parameter == DxfBlockElementKind.XY;
                default:
                    return parameter == DxfBlockElementKind.Linear
                        || parameter == DxfBlockElementKind.Polar
                        || parameter == DxfBlockElementKind.XY;
            }
        }

        /// <summary>BACTION: "Enter action type [...] &lt;Move&gt;:", "Select parameter:", then the prompts of the action.</summary>
        private static IEnumerable<CadPrompt> BlockAction(CadCommandContext c)
        {
            CadBlockEditor editor = AuthoringEditor(c);

            if (editor == null)
            {
                yield break;
            }

            int last = (int)c.Remembered("BACTION.kind", 3.0);
            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.block-authoring.enter-action-type"),
                ActionKinds,
                ActionKinds[last]
            );
            string kind =
                c.Input.IsNone ? ActionKinds[last]
                : c.Input.Kind == CadInputKind.Keyword ? c.Input.Text
                : null;

            if (kind == null)
            {
                yield break;
            }

            c.Remember("BACTION.kind", Array.IndexOf(ActionKinds, kind));

            if (kind == "Lookup")
            {
                foreach (CadPrompt prompt in LookupAction(c, editor))
                {
                    yield return prompt;
                }

                yield break;
            }

            // The parameter: a point near its glyph; a pick that finds none or one an action cannot follow asks again.
            CadAuthoringElement parameter = null;

            while (parameter == null)
            {
                yield return CadPrompt.ForPoint(CadTexts.Get("cmd.block-authoring.select-parameter"));

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                // A parameter the action can follow before another, and a parameter before an action's bar.
                CadAuthoringElement At(Func<CadAuthoringElement, bool> wanted) =>
                    CadBlockAuthoring.ElementAt(editor, c.Input.Point, c.Session.PickAperture * 2.0, wanted);
                CadAuthoringElement found = At(e => e.IsParameter && Follows(kind, e.Kind)) ?? At(e => e.IsParameter);

                if (found == null)
                {
                    c.Write(CadTexts.Get("cmd.block-authoring.object-selected-is-not-a-parameter"));
                    continue;
                }

                if (!Follows(kind, found.Kind))
                {
                    c.Write(InvalidParameter(kind));
                    continue;
                }

                parameter = found;
            }

            string name = editor.Name;
            string handle = parameter.Handle;
            DxfBlockElementKind pkind = parameter.Kind;

            // The point of the parameter the action is tied to, asked for a move, a stretch and an array: AutoCAD takes a point near
            // the one meant, or a keyword. A move and a stretch may follow any of them; the others follow the end.
            string followed = null;

            if ((kind == "Move" || kind == "sTretch" || kind == "Array") && pkind != DxfBlockElementKind.Point)
            {
                bool xy = pkind == DxfBlockElementKind.XY;
                string[] points = xy
                    ? new[] { "Base point", "Second point", "Xcorner", "Ycorner" } // not translated: a keyword
                    : new[] { "sTart point", "Second point" }; // not translated: a keyword
                DxfBlockElement shown = parameter.Element;

                // Enter takes the end, but for a move of a polar parameter the start, as AutoCAD 2021's "<Start>".
                bool fromStart = kind == "Move" && pkind == DxfBlockElementKind.Polar;

                while (true)
                {
                    yield return CadPrompt
                        .ForPoint(
                            CadTexts.Get("cmd.block-authoring.specify-parameter-point-to-associate-with"),
                            null,
                            points,
                            fromStart ? "Start"
                                : xy ? "Second"
                                : "Second point"
                        )
                        .WithoutOr();

                    string chosen;

                    if (c.Input.IsNone)
                    {
                        followed = fromStart ? "start" : null;
                        break;
                    }

                    if (c.Input.IsPoint)
                    {
                        chosen = NearestPoint(shown, c.Input.Point);
                    }
                    else if (c.Input.Kind == CadInputKind.Keyword)
                    {
                        chosen =
                            c.Input.Is("Second point") ? null
                            : c.Input.Is("Xcorner") ? "xCorner"
                            : c.Input.Is("Ycorner") ? "yCorner"
                            : "start";
                    }
                    else
                    {
                        yield break;
                    }

                    if (chosen != null && kind == "Array")
                    {
                        c.Write(CadTexts.Get("cmd.block-authoring.an-array-follows-the-second-point"));
                        continue;
                    }

                    followed = chosen;
                    break;
                }
            }

            switch (kind)
            {
                case "sTretch":
                case "Polar stretch":
                    foreach (
                        CadPrompt prompt in StretchAction(c, editor, handle, pkind, kind == "Polar stretch", followed)
                    )
                    {
                        yield return prompt;
                    }

                    break;
                case "Array":
                    foreach (CadPrompt prompt in ArrayAction(c, editor, handle, pkind))
                    {
                        yield return prompt;
                    }

                    break;
                default:
                    foreach (CadPrompt prompt in SimpleAction(c, editor, handle, pkind, kind, followed))
                    {
                        yield return prompt;
                    }

                    break;
            }
        }

        /// <summary>The word of the point of a parameter nearest a point given: null for the end point, else start, xCorner or yCorner.</summary>
        private static string NearestPoint(DxfBlockElement parameter, GeoPoint2 at)
        {
            if (!parameter.Base.HasValue || !parameter.End.HasValue)
            {
                return null;
            }

            var start = new GeoPoint2(parameter.Base.Value.X, parameter.Base.Value.Y);
            var end = new GeoPoint2(parameter.End.Value.X, parameter.End.Value.Y);
            string nearest = null;
            double best = (at - end).Length;

            void Try(string word, GeoPoint2 point)
            {
                if ((at - point).Length < best)
                {
                    nearest = word;
                    best = (at - point).Length;
                }
            }

            Try("start", start);

            if (parameter.Kind == DxfBlockElementKind.XY)
            {
                Try("xCorner", new GeoPoint2(end.X, start.Y));
                Try("yCorner", new GeoPoint2(start.X, end.Y));
            }

            return nearest;
        }

        private static List<DxfEntity> EntitiesOf(CadCommandContext c, IReadOnlyList<string> handles)
        {
            var entities = new List<DxfEntity>();

            foreach (string handle in handles)
            {
                DxfEntity entity = c.Document.FindEntity(handle);

                if (entity != null && !entity.IsErased)
                {
                    entities.Add(entity);
                }
            }

            return entities;
        }

        /// <summary>Move, Scale, Rotate and Flip: the objects. AutoCAD 2021 asks no location of the action.</summary>
        private static IEnumerable<CadPrompt> SimpleAction(
            CadCommandContext c,
            CadBlockEditor editor,
            string handle,
            DxfBlockElementKind pkind,
            string kind,
            string followed
        )
        {
            c.Write(CadTexts.Get("cmd.block-authoring.specify-selection-set-for-action"));
            yield return CadPrompt.ForSelection(CadTexts.Get("cmd.common.select-objects"));
            IReadOnlyList<string> picked = c.Input.Handles;

            if (picked.Count == 0)
            {
                yield break;
            }

            List<DxfEntity> entities = EntitiesOf(c, picked);
            string blockName = editor.Name;

            CadEditResult made = c.Apply(
                new[] { new CadEditRecord(CadEditRecordKind.TableChanged, null, kind + " action", null, null) }, // not translated: the name of an edit, read by programs
                s =>
                {
                    DxfBlockTableRecord block = s.Database.BlockTable[blockName];
                    DxfBlockElement parameter = CadBlockAuthoring.Find(block, handle);
                    object typed = parameter?.Parameter
                        ?? throw new InvalidOperationException(
                            CadTexts.Get("cmd.block-authoring.the-parameter-is-no-longer-in")
                        );
                    IEnumerable<DxfEntity> acted = entities;

                    switch (kind)
                    {
                        case "Move":
                            if (typed is DxfBlockLinearParameter linear)
                            {
                                block.AddMoveAction(linear, acted);
                            }
                            else if (typed is DxfBlockXYParameter xy)
                            {
                                block.AddMoveAction(xy, acted);
                            }
                            else if (typed is DxfBlockPolarParameter polar)
                            {
                                block.AddMoveAction(polar, acted);
                            }
                            else if (typed is DxfBlockPointParameter point)
                            {
                                block.AddMoveAction(point, acted);
                            }

                            CadDynamicBlockMaker.Follow(block, followed);
                            break;
                        case "Scale":
                            if (typed is DxfBlockPolarParameter turned)
                            {
                                block.AddScaleAction(turned, acted);
                            }
                            else if (typed is DxfBlockLinearParameter scaled)
                            {
                                block.AddScaleAction(scaled, acted);
                            }
                            else
                            {
                                throw new NotSupportedException(
                                    CadTexts.Get("cmd.block-authoring.a-scale-action-follows-a-linear")
                                );
                            }

                            break;
                        case "Rotate":
                            block.AddRotateAction((DxfBlockRotationParameter)typed, acted);
                            break;
                        default:
                            block.AddFlipAction((DxfBlockFlipParameter)typed, acted);
                            break;
                    }

                    SetApart(block);
                }
            );

            if (!made.Succeeded)
            {
                c.Write(made.Message);
            }
        }

        /// <summary>
        /// The newest action of a block, which AutoCAD 2021 asks no location for, set off the point of its parameter where the
        /// library puts it, as a new lookup action is: a tenth of the block's size along x and back along y, once more for each
        /// action that stands there already, so that two actions of one parameter are picked apart.
        /// </summary>
        private static void SetApart(DxfBlockTableRecord block)
        {
            List<DxfBlockElement> elements = DxfBlockAuthoring.Elements(block);
            DxfBlockElement made = elements.LastOrDefault(e => !e.IsParameter);

            if (made?.At == null)
            {
                return;
            }

            double step = CadBlockAuthoring.ExtentOf(block) * 0.1;

            if (!(step > Tolerance.Default.EqualPoint))
            {
                return;
            }

            GeoPoint3 at = made.At.Value;
            GeoPoint3 place;
            int k = 0;

            do
            {
                k++;
                place = new GeoPoint3(at.X + k * step, at.Y - k * step, at.Z);
            } while (
                elements.Any(e => !e.IsParameter && e.At.HasValue && e.At.Value.IsEqualTo(place, Tolerance.Default))
            );

            DxfBlockAuthoring.SetLocation(made, place);
        }

        /// <summary>Stretch and Polar stretch: the frame, the objects to stretch, for a polar stretch the objects to turn only.</summary>
        private static IEnumerable<CadPrompt> StretchAction(
            CadCommandContext c,
            CadBlockEditor editor,
            string handle,
            DxfBlockElementKind pkind,
            bool polar,
            string followed
        )
        {
            yield return CadPrompt.ForPoint(
                CadTexts.Get("cmd.block-authoring.specify-first-corner-of-stretch-frame"),
                null,
                new[] { "CPolygon" }
            );
            GeoPoint2 corner = default,
                opposite = default;
            List<GeoPoint2> polygon = null;

            if (c.Input.Is("CPolygon"))
            {
                polygon = new List<GeoPoint2>();

                while (true)
                {
                    yield return CadPrompt.ForPoint(
                        polygon.Count == 0
                            ? CadTexts.Get("cmd.block-authoring.first-polygon-point")
                            : CadTexts.Get("cmd.block-authoring.specify-endpoint-of-line"),
                        polygon.Count == 0 ? (GeoPoint2?)null : polygon[polygon.Count - 1],
                        polygon.Count == 0 ? null : new[] { "Undo" }
                    );

                    if (c.Input.IsPoint)
                    {
                        // The sides refused as a selection's polygon refuses them.
                        string refusal = PolygonNextPointRefusal(polygon, c.Input.Point);

                        if (refusal != null)
                        {
                            c.Write(refusal);
                        }
                        else
                        {
                            polygon.Add(c.Input.Point);
                        }
                    }
                    else if (c.Input.Is("Undo"))
                    {
                        polygon.RemoveAt(polygon.Count - 1);
                    }
                    else if (!c.Input.IsNone)
                    {
                        yield break;
                    }
                    else if (polygon.Count >= 3)
                    {
                        // A side that only touches another is let in at its pick and refused here, as XCLIP refuses it.
                        if (!IsSelfIntersecting(polygon, ClipIntersectionTolerance(ClipScale(polygon))))
                        {
                            break;
                        }

                        c.Write(CadTexts.Get("cmd.block-authoring.invalid-point-polygon-segments-cannot-intersect"));
                    }
                }
            }
            else if (c.Input.IsPoint)
            {
                corner = c.Input.Point;
                yield return CadPrompt.ForPoint(CadTexts.Get("cmd.common.specify-opposite-corner"), corner);

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                opposite = c.Input.Point;
            }
            else
            {
                yield break;
            }

            c.Write(CadTexts.Get("cmd.block-authoring.specify-objects-to-stretch"));
            yield return CadPrompt.ForSelection(CadTexts.Get("cmd.common.select-objects"));

            if (c.Input.Handles.Count == 0)
            {
                yield break;
            }

            List<string> stretched = Reached(c, c.Input.Handles, corner, opposite, polygon);

            if (stretched.Count == 0)
            {
                yield break;
            }

            IReadOnlyList<string> turned = new string[0];

            if (polar)
            {
                c.Write(CadTexts.Get("cmd.block-authoring.specify-objects-to-rotate-only"));
                yield return CadPrompt.ForSelection(CadTexts.Get("cmd.common.select-objects"));
                turned = c.Input.Handles;
            }

            List<DxfEntity> entities = EntitiesOf(c, stretched);
            List<DxfEntity> rotateOnly = EntitiesOf(c, turned);
            string blockName = editor.Name;

            CadEditResult made = c.Apply(
                new[]
                {
                    new CadEditRecord(
                        CadEditRecordKind.TableChanged,
                        null,
                        polar ? "Polar stretch action" : "Stretch action", // not translated: the name of an edit, read by programs
                        null,
                        null
                    ),
                },
                s =>
                {
                    DxfBlockTableRecord block = s.Database.BlockTable[blockName];
                    DxfBlockElement parameter = CadBlockAuthoring.Find(block, handle);
                    object typed = parameter?.Parameter
                        ?? throw new InvalidOperationException(
                            CadTexts.Get("cmd.block-authoring.the-parameter-is-no-longer-in")
                        );

                    if (!polar)
                    {
                        CadDynamicBlockMaker.AddStretch(block, typed, corner, opposite, polygon, entities, 1.0, 0.0);
                        CadDynamicBlockMaker.Follow(block, followed);
                    }
                    else if (polygon != null)
                    {
                        block.AddPolarStretchWithin((DxfBlockPolarParameter)typed, polygon, entities, rotateOnly);
                    }
                    else
                    {
                        block.AddPolarStretchAction(
                            (DxfBlockPolarParameter)typed,
                            corner,
                            opposite,
                            entities,
                            rotateOnly
                        );
                    }

                    SetApart(block);
                }
            );

            if (!made.Succeeded)
            {
                c.Write(made.Message);
            }
        }

        /// <summary>
        /// The objects of a selection a stretch action can hold: those with a point in the frame, of a kind it takes. ALL and a
        /// window take others too, which are left out and counted on the command line rather than refusing the whole action.
        /// </summary>
        private static List<string> Reached(
            CadCommandContext c,
            IReadOnlyList<string> selected,
            GeoPoint2 corner,
            GeoPoint2 opposite,
            List<GeoPoint2> polygon
        )
        {
            double slack = Tolerance.Default.EqualPoint;
            var area = polygon == null ? null : new GeoPolygon2(polygon);
            var reached = new List<string>();
            int left = 0;

            foreach (string handle in selected)
            {
                DxfEntity entity = c.Document.FindEntity(handle);

                if (entity == null || entity.IsErased)
                {
                    continue;
                }

                bool inside =
                    DxfBlockTableRecord
                        .StretchPoints(entity, true)
                        ?.Any(p =>
                            area == null
                                ? p.X >= Math.Min(corner.X, opposite.X) - slack
                                    && p.X <= Math.Max(corner.X, opposite.X) + slack
                                    && p.Y >= Math.Min(corner.Y, opposite.Y) - slack
                                    && p.Y <= Math.Max(corner.Y, opposite.Y) + slack
                                : area.Contains(new GeoPoint2(p.X, p.Y), Tolerance.Default)
                        ) == true;

                if (inside)
                {
                    reached.Add(handle);
                }
                else
                {
                    left++;
                }
            }

            if (left > 0)
            {
                c.Write(CadTexts.Plural("cmd.block-authoring.objects-with-no-point-a-stretch", left));
            }

            return reached;
        }

        /// <summary>Array: the objects, the distance between rows (an XY parameter) and between columns.</summary>
        private static IEnumerable<CadPrompt> ArrayAction(
            CadCommandContext c,
            CadBlockEditor editor,
            string handle,
            DxfBlockElementKind pkind
        )
        {
            c.Write(CadTexts.Get("cmd.block-authoring.specify-selection-set-for-action"));
            yield return CadPrompt.ForSelection(CadTexts.Get("cmd.common.select-objects"));
            IReadOnlyList<string> picked = c.Input.Handles;

            if (picked.Count == 0)
            {
                yield break;
            }

            double? rows = 0.0;
            double? columns = null;

            if (pkind == DxfBlockElementKind.XY)
            {
                rows = null;

                while (!rows.HasValue)
                {
                    yield return CadPrompt.ForPoint(
                        CadTexts.Get("cmd.block-authoring.enter-the-distance-between-rows-or"),
                        null,
                        null,
                        null,
                        true
                    );

                    if (c.Input.IsPoint)
                    {
                        GeoPoint2 corner = c.Input.Point;
                        yield return CadPrompt.ForPoint(CadTexts.Get("cmd.common.specify-opposite-corner"), corner);

                        if (!c.Input.IsPoint)
                        {
                            yield break;
                        }

                        GeoVector2 size = c.Session.Ucs.ToUcs(c.Input.Point - corner);
                        double dx = Math.Abs(size.X);
                        double dy = Math.Abs(size.Y);

                        if (
                            double.IsNaN(dx)
                            || double.IsInfinity(dx)
                            || double.IsNaN(dy)
                            || double.IsInfinity(dy)
                            || dx <= c.Session.Tolerance.EqualPoint
                            || dy <= c.Session.Tolerance.EqualPoint
                        )
                        {
                            c.Write(CadTexts.Get("cmd.block-authoring.the-value-must-be-above-the"));
                            continue;
                        }

                        columns = dx;
                        rows = dy;
                    }
                    else if (c.Input.IsNone)
                    {
                        c.Write(CadTexts.Get("cmd.common.value-positive-nonzero"));
                    }
                    else if (c.Input.Kind == CadInputKind.Text)
                    {
                        if (
                            !CadUnits.TryLength(c.Input.Text, c.Database.Lunits, out double v)
                            || double.IsNaN(v)
                            || double.IsInfinity(v)
                            || v <= 0.0
                        )
                        {
                            c.Write(CadTexts.Get("cmd.common.value-positive-nonzero"));
                            continue;
                        }

                        if (v <= c.Session.Tolerance.EqualPoint)
                        {
                            c.Write(CadTexts.Get("cmd.block-authoring.the-value-must-be-above-the"));
                            continue;
                        }

                        rows = v;
                    }
                    else
                    {
                        yield break;
                    }
                }
            }

            if (!columns.HasValue)
            {
                foreach (
                    CadPrompt prompt in AskPositiveDistance(
                        c,
                        CadTexts.Get("cmd.block-authoring.enter-the-distance-between-columns"),
                        null,
                        v => columns = v
                    )
                )
                {
                    yield return prompt;
                }
            }

            if (!columns.HasValue)
            {
                yield break;
            }

            List<DxfEntity> entities = EntitiesOf(c, picked);
            string blockName = editor.Name;
            double rowDistance = rows.Value;
            double columnDistance = columns.Value;

            CadEditResult made = c.Apply(
                new[] { new CadEditRecord(CadEditRecordKind.TableChanged, null, "Array action", null, null) }, // not translated: the name of an edit, read by programs
                s =>
                {
                    DxfBlockTableRecord block = s.Database.BlockTable[blockName];
                    DxfBlockElement parameter = CadBlockAuthoring.Find(block, handle);
                    object typed = parameter?.Parameter
                        ?? throw new InvalidOperationException(
                            CadTexts.Get("cmd.block-authoring.the-parameter-is-no-longer-in")
                        );

                    if (typed is DxfBlockXYParameter xy)
                    {
                        block.AddArrayAction(xy, entities, columnDistance, rowDistance);
                    }
                    else if (typed is DxfBlockLinearParameter linear)
                    {
                        block.AddArrayAction(linear, entities, columnDistance);
                    }
                    else
                    {
                        throw new NotSupportedException(
                            CadTexts.Get("cmd.block-authoring.an-array-action-follows-a-linear")
                        );
                    }
                }
            );

            if (!made.Succeeded)
            {
                c.Write(made.Message);
            }
        }

        /// <summary>Asks a strictly positive finite distance above the point tolerance, repeating until one is given or the command is cancelled.</summary>
        private static IEnumerable<CadPrompt> AskPositiveDistance(
            CadCommandContext c,
            string message,
            GeoPoint2? basePoint,
            Action<double> got
        )
        {
            while (true)
            {
                yield return CadPrompt.ForDistance(message, basePoint);

                if (c.Input.IsNone)
                {
                    c.Write(CadTexts.Get("cmd.common.value-positive-nonzero"));
                    continue;
                }

                if (c.Input.Kind != CadInputKind.Number)
                {
                    yield break;
                }

                if (double.IsNaN(c.Input.Number) || double.IsInfinity(c.Input.Number) || c.Input.Number <= 0.0)
                {
                    c.Write(CadTexts.Get("cmd.common.value-positive-nonzero"));
                    continue;
                }

                if (c.Input.Number <= c.Session.Tolerance.EqualPoint)
                {
                    c.Write(CadTexts.Get("cmd.block-authoring.the-value-must-be-above-the"));
                    continue;
                }

                got(c.Input.Number);
                yield break;
            }
        }

        // ----- BCONSTRUCTION -----

        /// <summary>
        /// BCONSTRUCTION: "Select objects or [Show all/Hide all]:", then "Enter an option [Convert/Revert] &lt;Convert&gt;:", in
        /// AutoCAD 2021's words.
        /// </summary>
        private static IEnumerable<CadPrompt> BlockConstruction(CadCommandContext c)
        {
            CadBlockEditor editor = AuthoringEditor(c);

            if (editor == null)
            {
                yield break;
            }

            yield return CadPrompt.ForSelection(
                CadTexts.Get("cmd.common.select-objects"),
                new[] { "Show all", "Hide all" }
            );

            if (c.Input.Kind == CadInputKind.Keyword)
            {
                if (CadConstructionGeometry.Of(editor.Space.Block).Count == 0)
                {
                    c.Write(CadTexts.Get("cmd.block-authoring.no-construction-geometry-exists-in-the"));
                }
                else
                {
                    c.Document.ShowConstructionGeometry(c.Input.Is("Show all"));
                }

                yield break;
            }

            if (c.Input.Kind != CadInputKind.Selection || c.Input.Handles.Count == 0)
            {
                yield break;
            }

            // The parameters and actions picked with the objects are no geometry.
            List<string> picked = c.Input.Handles.Where(h => editor.ElementOf(h) == null).ToList();
            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.common.enter-an-option"),
                new[] { "Convert", "Revert" },
                "Convert"
            );
            bool convert = !c.Input.Is("Revert");
            CadEditResult result = c.Document.SetConstructionGeometry(picked, convert, out int changed);

            if (!result.Succeeded)
            {
                c.Write(result.Message);
                yield break;
            }

            c.Write(
                convert
                    ? CadTexts.Plural("cmd.block-authoring.converted-to-construction", changed)
                    : CadTexts.Plural("cmd.block-authoring.objects-reverted", changed)
            );
        }

        // ----- BATTORDER -----

        /// <summary>
        /// BATTORDER: the Attribute Order dialog, the order INSERT asks the values in; with no window, the tags typed in the
        /// order wanted, separated by commas, those left out following as they stand.
        /// </summary>
        private static IEnumerable<CadPrompt> BlockAttributeOrder(CadCommandContext c)
        {
            CadBlockEditor editor = AuthoringEditor(c);

            if (editor == null)
            {
                yield break;
            }

            // A constant attribute is asked no value, and AutoCAD does not list it.
            List<DxfAttributeDefinition> definitions = editor
                .Space.Block.OfType<DxfAttributeDefinition>()
                .Where(d => !d.IsErased && !d.Constant)
                .ToList();

            if (definitions.Count == 0)
            {
                c.Write(CadTexts.Get("cmd.block-authoring.the-block-has-no-attribute-definitions"));
                yield break;
            }

            var request = new CadAttributeOrderRequest(editor.Name);

            foreach (DxfAttributeDefinition definition in definitions)
            {
                request.Rows.Add(new CadAttributeOrderRow(definition.Handle, definition.Tag));
            }

            List<string> order;

            if (c.Session.Request("BATTORDER", c.Document, request))
            {
                // A row the window took out keeps its definition, which follows the rows left.
                order =
                    request.Action == CadDialogAction.Ok
                        ? request.Rows.Select(r => r.Handle).ToList()
                        : new List<string>();
            }
            else
            {
                yield return CadPrompt.ForString(
                    CadTexts.Get("cmd.block-authoring.enter-attribute-tags-in-order"),
                    string.Join(",", definitions.Select(d => d.Tag))
                );
                order = new List<string>();

                if (c.Input.IsNone || c.Input.Text == null)
                {
                    yield break;
                }

                foreach (string part in c.Input.Text.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    string tag = part.Trim();
                    DxfAttributeDefinition named = definitions.FirstOrDefault(d =>
                        !order.Contains(d.Handle) && string.Equals(d.Tag, tag, StringComparison.OrdinalIgnoreCase)
                    );

                    if (named == null)
                    {
                        c.Write(
                            CadTexts.Format("cmd.block-authoring.the-block-has-no-attribute", tag.ToUpperInvariant())
                        );
                        yield break;
                    }

                    order.Add(named.Handle);
                }
            }

            if (order.Count > 0)
            {
                CadEditResult result = c.Document.SetAttributeOrder(order);

                if (!result.Succeeded)
                {
                    c.Write(result.Message);
                }
            }
        }

        // ----- BVSTATE, BVHIDE, BVSHOW -----

        /// <summary>BVSTATE: the Visibility States dialog; with no window, -BVSTATE's prompts.</summary>
        private static IEnumerable<CadPrompt> BlockVisibilityStates(CadCommandContext c)
        {
            CadBlockEditor editor = AuthoringEditor(c);

            if (editor == null)
            {
                yield break;
            }

            if (!editor.Space.Block.GetVisibilityStates().Any())
            {
                c.Write(CadTexts.Get("cmd.block-authoring.no-visibility-parameter-present"));
                yield break;
            }

            if (c.Session.Request("BVSTATE", c.Document, new CadVisibilityStatesRequest(c.Document)))
            {
                yield break;
            }

            foreach (CadPrompt prompt in BlockVisibilityStatesTyped(c))
            {
                yield return prompt;
            }
        }

        /// <summary>-BVSTATE: "Enter an option [New/Set/Delete] &lt;Set&gt;:".</summary>
        private static IEnumerable<CadPrompt> BlockVisibilityStatesTyped(CadCommandContext c)
        {
            CadBlockEditor editor = AuthoringEditor(c);

            if (editor == null)
            {
                yield break;
            }

            if (!editor.Space.Block.GetVisibilityStates().Any())
            {
                c.Write(CadTexts.Get("cmd.block-authoring.no-visibility-parameter-present"));
                yield break;
            }

            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.common.enter-an-option"),
                new[] { "New", "Set", "Delete" },
                "Set"
            );
            string option = c.Input.IsNone ? "Set" : c.Input.Text;

            if (option == "New")
            {
                yield return CadPrompt.ForString(
                    CadTexts.Get("cmd.block-authoring.enter-name-of-new-visibility-state")
                );
                string name = c.Input.Text;

                if (c.Input.IsNone || name == null)
                {
                    yield break;
                }

                yield return CadPrompt.ForKeyword(
                    CadTexts.Get("cmd.block-authoring.enter-object-visibility-for-new-state"),
                    new[] { "Hide all", "Show all", "Current visibility" },
                    "Show all"
                );
                string how = c.Input.IsNone ? "Show all" : c.Input.Text; // not translated: a keyword
                CadEditResult result = c.Document.AddVisibilityState(name, how);

                if (!result.Succeeded)
                {
                    c.Write(result.Message);
                }
            }
            else if (option == "Delete")
            {
                yield return CadPrompt.ForString(CadTexts.Get("cmd.block-authoring.enter-visibility-state-name-s-to"));

                if (c.Input.IsNone || c.Input.Text == null)
                {
                    yield break;
                }

                CadEditResult result = c.Document.DeleteVisibilityStates(
                    c.Input.Text.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                        .Select(n => n.Trim())
                        .ToList()
                );

                if (!result.Succeeded)
                {
                    c.Write(result.Message);
                }
            }
            else
            {
                while (true)
                {
                    yield return CadPrompt
                        .ForKeywordOrText(
                            CadTexts.Get("cmd.block-authoring.enter-visibility-state-name-to-make"),
                            new[] { "?" },
                            null
                        )
                        .KeepingSpacesWhenTyped();

                    if (c.Input.Is("?"))
                    {
                        c.Write(
                            CadTexts.Format(
                                "cmd.block-authoring.current-visibility-state",
                                (editor.VisibilityState ?? string.Empty)
                            )
                        );

                        foreach (string state in editor.VisibilityStates)
                        {
                            c.Write("  " + state);
                        }

                        continue;
                    }

                    if (c.Input.Kind != CadInputKind.Text)
                    {
                        yield break;
                    }

                    CadEditResult result = c.Document.SetBlockEditorVisibilityState(c.Input.Text.Trim());

                    if (!result.Succeeded)
                    {
                        c.Write(CadTexts.Get("cmd.block-authoring.invalid-visibility-state"));
                        continue;
                    }

                    yield break;
                }
            }
        }

        /// <summary>BVHIDE and BVSHOW: "Select objects to hide:", then "Hide for current state or all visibility states [Current/All] &lt;Current&gt;:".</summary>
        private static IEnumerable<CadPrompt> BlockVisibilityObjects(CadCommandContext c, bool show)
        {
            CadBlockEditor editor = AuthoringEditor(c);

            if (editor == null)
            {
                yield break;
            }

            if (!editor.Space.Block.GetVisibilityStates().Any())
            {
                c.Write(CadTexts.Get("cmd.block-authoring.no-visibility-parameter-present"));
                yield break;
            }

            yield return CadPrompt
                .ForSelection(
                    show
                        ? CadTexts.Get("cmd.block-authoring.select-objects-to-make-visible")
                        : CadTexts.Get("cmd.block-authoring.select-objects-to-hide")
                )
                .TakingObjectsOnly();
            IReadOnlyList<string> picked = c.Input.Handles;

            if (picked.Count == 0)
            {
                yield break;
            }

            yield return CadPrompt.ForKeyword(
                show
                    ? CadTexts.Get("cmd.block-authoring.make-visible-for-current-state-or")
                    : CadTexts.Get("cmd.block-authoring.hide-for-current-state-or-all"),
                new[] { "Current", "All" },
                "Current"
            );
            bool all = c.Input.Is("All");
            CadEditResult result = c.Document.SetObjectVisibility(picked, show, all);

            if (!result.Succeeded)
            {
                c.Write(result.Message);
            }
        }
    }

    /// <summary>
    /// The Visibility States dialog of BVSTATE, as data the command hands the window: the document whose Block Editor is open.
    /// The window changes the states through the document (each change an undo step), so that its list is read again from
    /// <see cref="CadBlockEditor.VisibilityStates"/> after each.
    /// </summary>
    public sealed class CadVisibilityStatesRequest
    {
        internal CadVisibilityStatesRequest(CadDocument document)
        {
            Document = document;
        }

        /// <summary>Gets the document the dialog works on.</summary>
        public CadDocument Document { get; }
    }

    /// <summary>
    /// The Attribute Order dialog of BATTORDER, as data the command hands the window: a row for each attribute definition of
    /// the block open that is not constant, in the block's order. The window moves the rows and answers OK or Cancel.
    /// </summary>
    public sealed class CadAttributeOrderRequest
    {
        internal CadAttributeOrderRequest(string block)
        {
            Block = block;
        }

        /// <summary>Gets the name of the block.</summary>
        public string Block { get; }

        /// <summary>Gets the rows, in the order INSERT asks the values in; the window moves them.</summary>
        public IList<CadAttributeOrderRow> Rows { get; } = new List<CadAttributeOrderRow>();

        /// <summary>Gets or sets what the dialog was closed with: OK or Cancel; Cancel until set.</summary>
        public CadDialogAction Action { get; set; } = CadDialogAction.Cancel;
    }

    /// <summary>A row of the Attribute Order dialog: an attribute definition by its handle, shown by its tag.</summary>
    public sealed class CadAttributeOrderRow
    {
        internal CadAttributeOrderRow(string handle, string tag)
        {
            Handle = handle;
            Tag = tag;
        }

        /// <summary>Gets the handle of the definition.</summary>
        public string Handle { get; }

        /// <summary>Gets the tag.</summary>
        public string Tag { get; }
    }

    /// <summary>
    /// The Block Authoring Palettes, as data BAUTHORPALETTE and BAUTHORPALETTECLOSE hand the window: shown or closed. The palette
    /// is a window of its own that starts BPARAMETER and BACTION with their kind answered.
    /// </summary>
    public sealed class CadAuthoringPaletteRequest
    {
        internal CadAuthoringPaletteRequest(bool show)
        {
            Show = show;
        }

        /// <summary>Gets whether the palettes are to be shown, else closed.</summary>
        public bool Show { get; }
    }

    /// <summary>
    /// The Test Block window of BTESTBLOCK, as data the command hands the window: a copy of the drawing with the block as the
    /// editor holds it, inserted alone in model space, and the name the window is given. The window opens it as a drawing.
    /// </summary>
    public sealed class CadTestBlockRequest
    {
        internal CadTestBlockRequest(DxfDatabase database, string title)
        {
            Database = database;
            Title = title;
        }

        /// <summary>Gets the copy of the drawing the block is tried in.</summary>
        public DxfDatabase Database { get; }

        /// <summary>Gets the title of the window: "Test Block Window - DOOR".</summary>
        public string Title { get; }
    }
}
