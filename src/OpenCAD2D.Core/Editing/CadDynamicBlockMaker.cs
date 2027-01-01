using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Remote;

namespace OpenCAD2D
{
    /// <summary>
    /// Makes a block of the drawing dynamic from a spec, the way the Block Editor does by hand (BPARAMETER, BACTION, BVSTATE)
    /// but in one call: its parameters and the actions that follow them, written by the library's
    /// <see cref="DxfBlockTableRecord"/> <c>Add*</c> calls into the block itself, so that every INSERT of the block already
    /// placed becomes dynamic. The spec is JSON, read before anything is written, and every refusal is a sentence that names
    /// the parameter or action it is about. It is the <c>make_dynamic</c> edit of <see cref="CadMake"/>.
    /// </summary>
    internal static partial class CadDynamicBlockMaker
    {
        private const string Step = "BEDIT";
        private const double RadiansPerDegree = Math.PI / 180.0;

        private enum ParameterKind
        {
            Linear,
            Polar,
            Xy,
            Point,
            Rotation,
            Flip,
            Alignment,
            BasePoint,
            Visibility,
            Lookup,
        }

        private enum ActionKind
        {
            Move,
            Scale,
            Stretch,
            PolarStretch,
            Array,
            Rotate,
            Flip,
        }

        /// <summary>The values a distance or an angle may take: a list, or from a minimum to a maximum in steps.</summary>
        private sealed class SetSpec
        {
            public List<double> Values;
            public double Minimum;
            public double Maximum;
            public double Increment;

            public DxfBlockParameterValueSet ToSet(bool angle)
            {
                double unit = angle ? RadiansPerDegree : 1.0;

                return Values != null
                    ? DxfBlockParameterValueSet.List(Values.Select(v => v * unit))
                    : DxfBlockParameterValueSet.Increments(Minimum * unit, Maximum * unit, Increment * unit);
            }
        }

        private sealed class StateSpec
        {
            public string Name;
            public List<int> Entities;
        }

        /// <summary>A row of a lookup table: its label and a cell for each input, a number, a text or a list of them.</summary>
        private sealed class RowSpec
        {
            public string Label;
            public List<object> Values;
        }

        private sealed class ParameterSpec
        {
            public string Where;
            public ParameterKind Kind;
            public string Label;
            public string SecondLabel;
            public GeoPoint2 From;
            public GeoPoint2 To;
            public double Radius;
            public double Angle;
            public SetSpec Set;
            public SetSpec SecondSet;
            public List<StateSpec> States;
            public List<string> Inputs;
            public List<RowSpec> Rows;
            public string Description;
            public string SecondDescription;
            public bool? Chain;
            public bool? Show;
            public GeoPoint2? LabelAt;
            public int? Grips;
            public bool? ReverseLookup;
            public string Unmatched;
        }

        private sealed class ActionSpec
        {
            public string Where;
            public ActionKind Kind;
            public string Parameter;
            public List<int> Entities;
            public GeoPoint2 Corner;
            public GeoPoint2 Opposite;
            public double Spacing;
            public double? RowSpacing;
            public GeoPoint2[] Polygon;
            public double Multiplier = 1.0;
            public double AngleOffset;

            /// <summary>The point of the parameter a move or a stretch follows: start, end, xCorner or yCorner; null for the end.</summary>
            public string Point;
        }

        private sealed class Spec
        {
            public List<ParameterSpec> Parameters = new List<ParameterSpec>();
            public List<ActionSpec> Actions = new List<ActionSpec>();

            /// <summary>Whether the spec has construction: the entities made construction geometry, as BCONSTRUCTION's Convert, null for all.</summary>
            public bool Converts;
            public List<int> Construction;

            /// <summary>The names of the grips insertion cycles through, in order, as BCYCLEORDER's; null where not given.</summary>
            public List<string> Cycling;

            /// <summary>The block properties table, null where not given.</summary>
            public TableSpec Table;

            /// <summary>The geometric constraints, the constraint parameters and the user parameters.</summary>
            public List<GeometricSpec> Constraints = new List<GeometricSpec>();
            public List<HeldSpec> Held = new List<HeldSpec>();
            public List<UserSpec> Users = new List<UserSpec>();
        }

        /// <summary>
        /// Makes the block dynamic, or gives it the parameters and actions of the spec anew: read and checked first, then written as
        /// one undo step, "BEDIT", inside the group a command or a plan has open too (the Block Editor is not opened). Where the
        /// spec or the block is refused nothing is changed; where the library refuses part way, the edit is taken back as every
        /// edit of the document is (inside an open group, the group with it).
        /// </summary>
        /// <param name="document">The drawing.</param>
        /// <param name="blockName">The block, a plain one or, with <paramref name="replace"/>, a dynamic one.</param>
        /// <param name="specText">The spec, JSON as <see cref="CadMake"/> lists it.</param>
        /// <param name="replace">Whether the parameters and actions of a block that is dynamic already are replaced.</param>
        /// <returns>The labels of the properties the INSERTs of the block show, in the order of its parameters.</returns>
        internal static IReadOnlyList<string> Make(
            CadDocument document,
            string blockName,
            string specText,
            bool replace
        )
        {
            DxfDatabase database = document.Database;
            Spec spec = Read(specText);
            DxfBlockTableRecord block = Eligible(document, blockName, replace);
            List<DxfEntity> entities = EntitiesOf(block);
            Check(spec, entities.Count);
            string name = block.Name;

            if (!Rehearse(database, block, spec) && document.IsInGroup)
            {
                throw new InvalidOperationException(
                    "The block " // not translated: what the MCP server and Remote read
                        + name
                        + " cannot be tried out beforehand, and a refusal part way inside the open group of a command or a plan would take the whole group back: make it dynamic outside the group."
                );
            }

            CadEditResult result = document.ApplyEdit(
                Step,
                new[] { new CadEditRecord(CadEditRecordKind.TableChanged, null, "Redefine block", null, name) }, // not translated: the name of an edit, read by programs
                s =>
                {
                    DxfBlockTableRecord target = s.Database.BlockTable[name];

                    if (replace)
                    {
                        bool constrained =
                            target.GeometricConstraints.Count
                                + target.ConstraintParameters.Count
                                + target.UserParameters.Count
                            > 0;
                        EraseConstraints(target);

                        if (target.IsDynamicBlock)
                        {
                            EraseAll(target);
                        }

                        // What is left of the network is known as joined already: the sides of a polyline constrained
                        // again would not be joined at its corners.
                        if (constrained)
                        {
                            DxfBlockConstraints.Release(target);
                            DropGraph(target);
                        }
                    }

                    Write(target, spec, EntitiesOf(target));
                    WriteTable(target, spec.Table, "The table"); // not translated: what the MCP server and Remote read
                    CadConstraints.RedrawDimensions(document, target);
                    UpdateAnonymous(target);
                }
            );

            if (!result.Succeeded)
            {
                throw new InvalidOperationException(result.Message);
            }

            return PropertiesShown(document.Database.BlockTable[name]);
        }

        /// <summary>The labels of the properties the INSERTs of a block show, in the order of its parameters.</summary>
        private static IReadOnlyList<string> PropertiesShown(DxfBlockTableRecord block)
        {
            var shown = new HashSet<string>(
                DxfBlockAuthoring.Elements(block).Where(e => e.ShowProperties).Select(e => e.Handle),
                StringComparer.OrdinalIgnoreCase
            );
            CadDynamicBlockInfo info = CadDynamicBlocks.Describe(block);
            var labels = new List<string>();

            if (info != null)
            {
                foreach (CadDynamicParameterInfo parameter in info.Parameters)
                {
                    // A point parameter gives two properties, its label with " X" and " Y" after it.
                    if (parameter.ElementKind == DxfBlockElementKind.Point)
                    {
                        labels.AddRange(parameter.Labels.SelectMany(l => new[] { l + " X", l + " Y" }));
                    }
                    else
                    {
                        labels.AddRange(parameter.Labels);
                    }
                }
            }

            labels.AddRange(block.ConstraintParameters.Where(p => shown.Contains(p.Handle)).Select(p => p.Name));
            labels.AddRange(block.UserParameters.Where(p => shown.Contains(p.NodeHandle)).Select(p => p.Name));
            return labels;
        }

        /// <summary>Why a drawing is too old to hold a dynamic block; null where it is not.</summary>
        internal static string TooOld(DxfDatabase database) =>
            string.CompareOrdinal(database.Version ?? string.Empty, "AC1024") >= 0 ? null
            : string.IsNullOrEmpty(database.Version) ? CadTexts.Get("cmd.dynamic-block-maker.no-file-version-too-old")
            : CadTexts.Format("cmd.dynamic-block-maker.version-too-old", database.Version);

        /// <summary>The block of the name where it can be made dynamic; refused, in words, where it cannot.</summary>
        private static DxfBlockTableRecord Eligible(CadDocument document, string blockName, bool replace)
        {
            DxfDatabase database = document.Database;

            if (!database.BlockTable.Has(blockName))
            {
                throw new ArgumentException(
                    "The drawing has no block "
                        + blockName
                        + ": BLOCK makes one from objects, list_blocks shows the ones it has."
                );
            }

            DxfBlockTableRecord block = database.BlockTable[blockName];

            if (
                block.IsLayout
                || block.IsAnonymous
                || block.IsFromExternalReference
                || block.IsDependent
                || block.Name.StartsWith("*", StringComparison.Ordinal)
            )
            {
                throw new InvalidOperationException(
                    CadTexts.Format("cmd.dynamic-block-maker.the-block-cannot-be-made-dynamic", block.Name)
                );
            }

            if (document.BlockEditor != null)
            {
                throw new InvalidOperationException(
                    CadTexts.Format("cmd.dynamic-block-maker.the-block-editor-is-open-on", document.BlockEditor.Name)
                );
            }

            if (document.RefEdit != null)
            {
                throw new InvalidOperationException(document.RefEdit.NotAllowedFor("BEDIT"));
            }

            if (TooOld(database) is string old)
            {
                throw new InvalidOperationException(old);
            }

            if (block.IsDynamicBlock && !replace)
            {
                throw new InvalidOperationException(
                    "The block " // not translated: what the MCP server and Remote read
                        + block.Name
                        + " is dynamic already: give replace to put the parameters and actions of this spec in the place of its own."
                );
            }

            return block;
        }

        /// <summary>The entities of a block the spec's indexes count: those not erased and not attribute definitions, in the order the block holds them.</summary>
        private static List<DxfEntity> EntitiesOf(DxfBlockTableRecord block) =>
            block.Where(e => !e.IsErased && !(e is DxfAttributeDefinition)).ToList();

        // ---- reading the spec ----

        private static Spec Read(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                throw new ArgumentException("The edit needs spec, the parameters and actions as JSON.");
            }

            object root;

            try
            {
                root = RemoteJson.Parse(text);
            }
            catch (FormatException exception)
            {
                throw new ArgumentException("The spec is not JSON: " + exception.Message, exception);
            }

            if (!(root is JsonObject top))
            {
                throw new ArgumentException("The spec is a JSON object with parameters and actions.");
            }

            var spec = new Spec();
            CheckKeys(
                top,
                "The spec", // not translated: what the MCP server and Remote read
                "parameters",
                "actions",
                "construction",
                "cycling",
                "table",
                "constraints",
                "constraintParameters",
                "userParameters"
            );
            JsonArray parameters = ListOf(top, "parameters", "The spec", "objects {kind, label, ...}"); // not translated: what the MCP server and Remote read
            JsonArray actions = ListOf(top, "actions", "The spec", "objects {kind, parameter, entities, ...}"); // not translated: what the MCP server and Remote read

            void Objects<T>(string key, string what, Func<JsonObject, string, T> read, List<T> into)
            {
                JsonArray list = ListOf(top, key, "The spec", "objects"); // not translated: what the MCP server and Remote read

                for (int i = 0; i < list.Count; i++)
                {
                    string where = what + " " + (i + 1).ToString(CultureInfo.InvariantCulture);
                    into.Add(
                        read(
                            list[i] as JsonObject ?? throw new ArgumentException(where + " is not a JSON object."),
                            where
                        )
                    );
                }
            }

            Objects("constraints", "Constraint", ReadGeometric, spec.Constraints);
            Objects("constraintParameters", "Constraint parameter", ReadHeld, spec.Held); // not translated: what the MCP server and Remote read
            Objects("userParameters", "User parameter", ReadUser, spec.Users); // not translated: what the MCP server and Remote read

            if (parameters.Count + spec.Constraints.Count + spec.Held.Count + spec.Users.Count == 0)
            {
                throw new ArgumentException("A dynamic block needs at least one parameter in the spec.");
            }

            for (int i = 0; i < parameters.Count; i++)
            {
                spec.Parameters.Add(
                    ReadParameter(
                        parameters[i] as JsonObject
                            ?? throw new ArgumentException("Parameter " + (i + 1) + " is not a JSON object."),
                        i + 1
                    )
                );
            }

            for (int i = 0; i < actions.Count; i++)
            {
                spec.Actions.Add(
                    ReadAction(
                        actions[i] as JsonObject
                            ?? throw new ArgumentException("Action " + (i + 1) + " is not a JSON object."),
                        i + 1
                    )
                );
            }

            if (top.ContainsKey("construction") && !(top.Get("construction") is JsonArray none && none.Count == 0))
            {
                spec.Converts = true;
                spec.Construction = Entities(top, "construction", "The spec", false); // not translated: what the MCP server and Remote read
            }

            if (top.ContainsKey("cycling"))
            {
                spec.Cycling = GripNames(top, "cycling", "The spec"); // not translated: what the MCP server and Remote read
            }

            if (top.Get("table") != null)
            {
                spec.Table = ReadTable(top.Get("table"), "The table"); // not translated: what the MCP server and Remote read
            }

            return spec;
        }

        /// <summary>A list of grip names, as BCYCLEORDER takes them; it may be empty, which leaves no grip to cycle through.</summary>
        private static List<string> GripNames(JsonObject o, string key, string where) =>
            ListOf(o, key, where, "grip names") // not translated: what the MCP server and Remote read
                .Select(item =>
                    item is string name && !string.IsNullOrWhiteSpace(name)
                        ? name.Trim()
                        : throw new ArgumentException(
                            where + ": " + key + " is a list of grip names, as [\"Width end\", \"Width start\"]."
                        )
                )
                .ToList();

        /// <summary>Refuses a member the object does not take, by its name: a misspelt key is not dropped silently.</summary>
        private static void CheckKeys(JsonObject o, string where, params string[] allowed)
        {
            foreach (KeyValuePair<string, object> member in o.Members)
            {
                if (Array.IndexOf(allowed, member.Key) < 0)
                {
                    throw new ArgumentException(
                        where
                            + " has the unknown key "
                            + member.Key
                            + ": it takes "
                            + string.Join(", ", allowed)
                            + " (the keys are case-sensitive)."
                    );
                }
            }
        }

        /// <summary>A member that is a list; an empty one where it is left out or null, refused where it is another kind of value.</summary>
        private static JsonArray ListOf(JsonObject o, string key, string where, string what)
        {
            object value = o.Get(key);

            if (value == null)
            {
                return new JsonArray();
            }

            return value as JsonArray
                ?? throw new ArgumentException(where + ": " + key + " is a list of " + what + ".");
        }

        private static string Normal(string word) =>
            (word ?? string.Empty)
                .Replace(" ", string.Empty)
                .Replace("_", string.Empty)
                .Replace("-", string.Empty)
                .ToLowerInvariant();

        private static ParameterSpec ReadParameter(JsonObject o, int number)
        {
            string kindWord = o.GetString("kind");
            var p = new ParameterSpec { Where = "Parameter " + number }; // not translated: what the MCP server and Remote read

            switch (Normal(kindWord))
            {
                case "linear":
                    p.Kind = ParameterKind.Linear;
                    break;
                case "polar":
                    p.Kind = ParameterKind.Polar;
                    break;
                case "xy":
                    p.Kind = ParameterKind.Xy;
                    break;
                case "point":
                    p.Kind = ParameterKind.Point;
                    break;
                case "rotation":
                    p.Kind = ParameterKind.Rotation;
                    break;
                case "flip":
                    p.Kind = ParameterKind.Flip;
                    break;
                case "alignment":
                    p.Kind = ParameterKind.Alignment;
                    break;
                case "basepoint":
                    p.Kind = ParameterKind.BasePoint;
                    break;
                case "visibility":
                    p.Kind = ParameterKind.Visibility;
                    break;
                case "lookup":
                    p.Kind = ParameterKind.Lookup;
                    break;
                default:
                    throw new ArgumentException(
                        p.Where
                            + (kindWord == null ? " has no kind" : " has the kind " + kindWord)
                            + ": a parameter is linear, polar, xy, point, rotation, flip, alignment, basePoint, visibility or lookup."
                    );
            }

            bool labelled = p.Kind != ParameterKind.Alignment && p.Kind != ParameterKind.BasePoint;

            if (labelled)
            {
                p.Label = Line(o, "label", p.Where, p.Kind.ToString().ToLowerInvariant() + " parameter"); // not translated: what the MCP server and Remote read
                p.Where += " (" + p.Label + ")";
            }
            else
            {
                p.Where += " (" + p.Kind.ToString().ToLowerInvariant() + ")";
            }

            CheckKeys(o, p.Where, ParameterKeys(p.Kind));

            if (labelled)
            {
                ReadOptions(o, p);
            }

            switch (p.Kind)
            {
                case ParameterKind.Linear:
                    p.From = Point(o, "from", p.Where, "the base point the distance is measured from"); // not translated: what the MCP server and Remote read
                    p.To = Point(o, "to", p.Where, "the end point it is measured to"); // not translated: what the MCP server and Remote read
                    p.Set = Set(o, "valueSet", p.Where);
                    break;
                case ParameterKind.Polar:
                    p.SecondLabel = Line(o, "angleLabel", p.Where, "polar parameter, the label of its angle"); // not translated: what the MCP server and Remote read
                    p.From = Point(o, "from", p.Where, "the base point"); // not translated: what the MCP server and Remote read
                    p.To = Point(o, "to", p.Where, "the end point"); // not translated: what the MCP server and Remote read
                    p.Set = Set(o, "valueSet", p.Where);
                    p.SecondSet = Set(o, "angleValueSet", p.Where);
                    break;
                case ParameterKind.Xy:
                    p.SecondLabel = Line(o, "yLabel", p.Where, "xy parameter, the label of its distance along y"); // not translated: what the MCP server and Remote read
                    p.From = Point(o, "from", p.Where, "the base point"); // not translated: what the MCP server and Remote read
                    p.To = Point(o, "to", p.Where, "the end point"); // not translated: what the MCP server and Remote read
                    p.Set = Set(o, "valueSet", p.Where);
                    p.SecondSet = Set(o, "yValueSet", p.Where);
                    break;
                case ParameterKind.Point:
                    p.From = Point(o, "at", p.Where, "the position of the parameter"); // not translated: what the MCP server and Remote read
                    break;
                case ParameterKind.Rotation:
                    p.From = Point(o, "at", p.Where, "the point the angle turns about"); // not translated: what the MCP server and Remote read
                    p.Radius = Number(o, "radius", p.Where, "how far its grip stands from that point"); // not translated: what the MCP server and Remote read
                    p.Angle = o.ContainsKey("angle")
                        ? Number(o, "angle", p.Where, "the block's own angle in degrees") // not translated: what the MCP server and Remote read
                        : 0.0;
                    p.Set = Set(o, "valueSet", p.Where);
                    break;
                case ParameterKind.Flip:
                    p.From = Point(o, "from", p.Where, "the start of the reflection line"); // not translated: what the MCP server and Remote read
                    p.To = Point(o, "to", p.Where, "the end of the reflection line"); // not translated: what the MCP server and Remote read
                    break;
                case ParameterKind.Alignment:
                    p.From = Point(o, "at", p.Where, "the point the block is aligned about"); // not translated: what the MCP server and Remote read
                    p.To = Point(o, "to", p.Where, "the point the alignment line runs to"); // not translated: what the MCP server and Remote read
                    break;
                case ParameterKind.BasePoint:
                    p.From = Point(o, "at", p.Where, "the base point"); // not translated: what the MCP server and Remote read
                    break;
                case ParameterKind.Visibility:
                    p.From = Point(o, "at", p.Where, "where its grip stands"); // not translated: what the MCP server and Remote read
                    p.States = ReadStates(o, p.Where);
                    break;
                default:
                    p.From = Point(o, "at", p.Where, "where its grip stands"); // not translated: what the MCP server and Remote read
                    ReadLookup(o, p);
                    break;
            }

            return p;
        }

        /// <summary>The options of a labelled parameter, as BPARAMETER asks them: descriptions, Chain, Palette and the label's place.</summary>
        private static void ReadOptions(JsonObject o, ParameterSpec p)
        {
            p.Description = Text(o, "description", p.Where);
            p.SecondDescription = Text(o, p.Kind == ParameterKind.Polar ? "angleDescription" : "yDescription", p.Where);
            p.Chain = YesNo(o, "chainActions", p.Where);
            p.Show = YesNo(o, "showProperties", p.Where);

            if (o.ContainsKey("grips"))
            {
                p.Grips = ReadGrips(o, p.Where, ElementKindOf(p.Kind));
            }

            if (o.ContainsKey("labelAt"))
            {
                p.LabelAt = Point(o, "labelAt", p.Where, "where the label stands"); // not translated: what the MCP server and Remote read
            }
        }

        /// <summary>The kind of element a kind of parameter is written as.</summary>
        private static DxfBlockElementKind ElementKindOf(ParameterKind kind) =>
            Enum.GetValues(typeof(DxfBlockElementKind)).Cast<DxfBlockElementKind>().First(k => KindOf(k) == kind);

        /// <summary>The number of grips of a parameter, one that BGRIPSET offers its kind.</summary>
        private static int ReadGrips(JsonObject o, string where, DxfBlockElementKind kind)
        {
            int[] counts = DxfDynamicBlockWriter.GripCounts(kind);
            double count = Number(o, "grips", where, "the number of grips"); // not translated: what the MCP server and Remote read

            return counts.Any(c => c == count)
                ? (int)count
                : throw new ArgumentException(
                    where + ": grips is " + string.Join(", ", counts) + " for this parameter."
                );
        }

        private static string[] ParameterKeys(ParameterKind kind)
        {
            string[] own = OwnKeys(kind);

            if (kind == ParameterKind.Alignment || kind == ParameterKind.BasePoint)
            {
                return own;
            }

            var keys = new List<string>(own) { "description", "showProperties", "labelAt", "grips" };

            if (kind == ParameterKind.Lookup)
            {
                keys.AddRange(new[] { "reverseLookup", "unmatched" });
            }

            if (kind == ParameterKind.Polar)
            {
                keys.Add("angleDescription");
            }
            else if (kind == ParameterKind.Xy)
            {
                keys.Add("yDescription");
            }

            // BPARAMETER asks Chain of the parameters an action can move the points of.
            if (
                kind == ParameterKind.Linear
                || kind == ParameterKind.Polar
                || kind == ParameterKind.Xy
                || kind == ParameterKind.Point
                || kind == ParameterKind.Rotation
            )
            {
                keys.Add("chainActions");
            }

            return keys.ToArray();
        }

        private static string[] OwnKeys(ParameterKind kind)
        {
            switch (kind)
            {
                case ParameterKind.Linear:
                    return new[] { "kind", "label", "from", "to", "valueSet" };
                case ParameterKind.Polar:
                    return new[] { "kind", "label", "angleLabel", "from", "to", "valueSet", "angleValueSet" };
                case ParameterKind.Xy:
                    return new[] { "kind", "label", "yLabel", "from", "to", "valueSet", "yValueSet" };
                case ParameterKind.Point:
                    return new[] { "kind", "label", "at" };
                case ParameterKind.Rotation:
                    return new[] { "kind", "label", "at", "radius", "angle", "valueSet" };
                case ParameterKind.Flip:
                    return new[] { "kind", "label", "from", "to" };
                case ParameterKind.Alignment:
                    return new[] { "kind", "at", "to" };
                case ParameterKind.BasePoint:
                    return new[] { "kind", "at" };
                case ParameterKind.Visibility:
                    return new[] { "kind", "label", "at", "states" };
                default:
                    return new[] { "kind", "label", "at", "inputs", "rows" };
            }
        }

        /// <summary>A member that is a line of text; null where it is left out.</summary>
        private static string Text(JsonObject o, string key, string where)
        {
            object value = o.Get(key);

            if (value == null)
            {
                return null;
            }

            return value is string text && text.IndexOfAny(new[] { '\r', '\n' }) < 0
                ? text.Trim()
                : throw new ArgumentException(where + ": " + key + " is one line of text.");
        }

        /// <summary>A member that is true or false; null where it is left out.</summary>
        private static bool? YesNo(JsonObject o, string key, string where)
        {
            object value = o.Get(key);

            if (value == null)
            {
                return null;
            }

            return value is bool flag ? flag : throw new ArgumentException(where + ": " + key + " is true or false.");
        }

        private static void ReadLookup(JsonObject o, ParameterSpec p)
        {
            p.Inputs = ReadInputs(o, p.Where);
            p.ReverseLookup = YesNo(o, "reverseLookup", p.Where);
            p.Unmatched = Text(o, "unmatched", p.Where);
            p.Rows = ReadRows(o, p.Where);

            if (p.Rows.Count == 0)
            {
                throw new ArgumentException(
                    p.Where
                        + " needs rows, as [{\"label\": \"Small\", \"values\": [100, 50]}]: one value for each input."
                );
            }

            foreach (RowSpec row in p.Rows)
            {
                CheckCells(row, p.Inputs, p.Where);
            }
        }

        private static List<string> ReadInputs(JsonObject o, string where)
        {
            var inputs = new List<string>();

            foreach (object item in ListOf(o, "inputs", where, "texts"))
            {
                if (!(item is string input) || string.IsNullOrWhiteSpace(input))
                {
                    throw new ArgumentException(
                        where
                            + ": inputs lists the labels of the properties its table reads, as [\"Width\", \"Height\"]."
                    );
                }

                inputs.Add(input.Trim());
            }

            if (inputs.Count == 0)
            {
                throw new ArgumentException(
                    where + " needs inputs, the labels of the properties its table reads, as [\"Width\", \"Height\"]."
                );
            }

            return inputs;
        }

        /// <summary>The rows {label, values} of a lookup table; a cell is kept as it is given, to be read by its column.</summary>
        private static List<RowSpec> ReadRows(JsonObject o, string where)
        {
            var made = new List<RowSpec>();

            foreach (object item in ListOf(o, "rows", where, "objects {label, values}")) // not translated: what the MCP server and Remote read
            {
                JsonObject row =
                    item as JsonObject
                    ?? throw new ArgumentException(where + ": a row is {\"label\": \"Small\", \"values\": [100, 50]}.");
                CheckKeys(row, where + ", a row,", "label", "values"); // not translated: what the MCP server and Remote read
                made.Add(
                    new RowSpec
                    {
                        Label = Line(row, "label", where, "lookup row"), // not translated: what the MCP server and Remote read
                        Values = ListOf(row, "values", where, "numbers").Cast<object>().ToList(),
                    }
                );
            }

            return made;
        }

        private static void CheckCells(RowSpec row, IReadOnlyList<string> inputs, string where)
        {
            if (row.Values.Count != inputs.Count)
            {
                throw new ArgumentException(
                    where
                        + ": the row "
                        + row.Label
                        + " has "
                        + row.Values.Count
                        + " values for "
                        + inputs.Count
                        + " inputs ("
                        + string.Join(", ", inputs)
                        + ")."
                );
            }
        }

        /// <summary>The values a cell holds: those of a list, else the cell itself.</summary>
        private static IEnumerable<object> ItemsOf(object cell) =>
            cell is JsonArray list && list.Count > 0 ? list.Cast<object>() : new[] { cell };

        private static List<StateSpec> ReadStates(JsonObject o, string where)
        {
            var states = new List<StateSpec>();
            JsonArray list = ListOf(o, "states", where, "objects {name, entities}"); // not translated: what the MCP server and Remote read

            if (list.Count == 0)
            {
                throw new ArgumentException(
                    where + " needs states, as [{\"name\": \"Open\", \"entities\": [0, 1]}]: the entities each shows."
                );
            }

            foreach (object item in list)
            {
                JsonObject state =
                    item as JsonObject
                    ?? throw new ArgumentException(where + ": a state is {\"name\": \"Open\", \"entities\": [0, 1]}.");
                CheckKeys(state, where + ", a state,", "name", "entities"); // not translated: what the MCP server and Remote read
                states.Add(
                    new StateSpec
                    {
                        Name = Line(state, "name", where, "visibility state"), // not translated: what the MCP server and Remote read
                        Entities = Entities(state, "entities", where + ", state " + state.GetString("name")), // not translated: what the MCP server and Remote read
                    }
                );
            }

            return states;
        }

        private static ActionSpec ReadAction(JsonObject o, int number)
        {
            string kindWord = o.GetString("kind");
            var a = new ActionSpec { Where = "Action " + number }; // not translated: what the MCP server and Remote read

            switch (Normal(kindWord))
            {
                case "move":
                    a.Kind = ActionKind.Move;
                    break;
                case "scale":
                    a.Kind = ActionKind.Scale;
                    break;
                case "stretch":
                    a.Kind = ActionKind.Stretch;
                    break;
                case "polarstretch":
                    a.Kind = ActionKind.PolarStretch;
                    break;
                case "array":
                    a.Kind = ActionKind.Array;
                    break;
                case "rotate":
                    a.Kind = ActionKind.Rotate;
                    break;
                case "flip":
                    a.Kind = ActionKind.Flip;
                    break;
                case "lookup":
                    throw new ArgumentException(
                        a.Where
                            + " is a lookup action, which the lookup parameter brings with it: give the lookup as a parameter, with its inputs and rows, and no action."
                    );
                default:
                    throw new ArgumentException(
                        a.Where
                            + (kindWord == null ? " has no kind" : " has the kind " + kindWord)
                            + ": an action is move, scale, stretch, polarStretch, array, rotate or flip."
                    );
            }

            a.Parameter = Line(
                o,
                "parameter",
                a.Where,
                a.Kind.ToString().ToLowerInvariant() + " action, the label of the parameter it follows" // not translated: what the MCP server and Remote read
            );
            a.Where += " (" + a.Kind.ToString().ToLowerInvariant() + " of " + a.Parameter + ")"; // not translated: what the MCP server and Remote read
            a.Entities = Entities(o, "entities", a.Where);
            CheckKeys(o, a.Where, ActionKeys(a.Kind));

            if (a.Kind == ActionKind.Stretch || a.Kind == ActionKind.PolarStretch)
            {
                ReadFrame(o, a);
            }

            if (a.Kind == ActionKind.Move || a.Kind == ActionKind.Stretch)
            {
                ReadFactors(o, a);
            }

            if (a.Kind == ActionKind.Array)
            {
                a.Spacing = Number(o, "spacing", a.Where, "the distance from one copy to the next along the parameter"); // not translated: what the MCP server and Remote read

                if (o.ContainsKey("rowSpacing"))
                {
                    a.RowSpacing = Number(o, "rowSpacing", a.Where, "the distance from one row to the next"); // not translated: what the MCP server and Remote read
                }
            }

            return a;
        }

        /// <summary>The stretch frame: a rectangle of two corners, or a crossing polygon of three points or more.</summary>
        private static void ReadFrame(JsonObject o, ActionSpec a)
        {
            string bad =
                a.Where // not translated: what the MCP server and Remote read
                + " needs frame, the stretch frame as a rectangle [x1, y1, x2, y2] or a crossing polygon [[x, y], [x, y], [x, y], ...] in the block's own coordinates.";

            if (!(o.Get("frame") is JsonArray frame) || frame.Count < 3)
            {
                throw new ArgumentException(bad);
            }

            if (frame.All(item => item is JsonArray))
            {
                a.Polygon = frame
                    .Cast<JsonArray>()
                    .Select(point =>
                        point.Count == 2
                            ? new GeoPoint2(AsNumber(point[0], bad), AsNumber(point[1], bad))
                            : throw new ArgumentException(bad)
                    )
                    .ToArray();
                return;
            }

            if (frame.Count != 4)
            {
                throw new ArgumentException(bad);
            }

            a.Corner = new GeoPoint2(AsNumber(frame[0], bad), AsNumber(frame[1], bad));
            a.Opposite = new GeoPoint2(AsNumber(frame[2], bad), AsNumber(frame[3], bad));
        }

        /// <summary>What BACTION asks of a move and a stretch besides the objects: the parameter's point, the multiplier and the angle offset.</summary>
        private static void ReadFactors(JsonObject o, ActionSpec a)
        {
            if (o.ContainsKey("multiplier"))
            {
                a.Multiplier = Number(o, "multiplier", a.Where, "what the distance moved is multiplied by"); // not translated: what the MCP server and Remote read

                if (a.Multiplier == 0.0)
                {
                    throw new ArgumentException(a.Where + ": the multiplier is not nought.");
                }
            }

            if (o.ContainsKey("angleOffset"))
            {
                a.AngleOffset = Number(o, "angleOffset", a.Where, "the angle in degrees the move is turned by"); // not translated: what the MCP server and Remote read
            }

            a.Point = Text(o, "parameterPoint", a.Where);
        }

        private static string[] ActionKeys(ActionKind kind)
        {
            switch (kind)
            {
                case ActionKind.Stretch:
                    return new[]
                    {
                        "kind",
                        "parameter",
                        "entities",
                        "frame",
                        "parameterPoint",
                        "multiplier",
                        "angleOffset",
                    };
                case ActionKind.PolarStretch:
                    return new[] { "kind", "parameter", "entities", "frame" };
                case ActionKind.Move:
                    return new[] { "kind", "parameter", "entities", "parameterPoint", "multiplier", "angleOffset" };
                case ActionKind.Array:
                    return new[] { "kind", "parameter", "entities", "spacing", "rowSpacing" };
                default:
                    return new[] { "kind", "parameter", "entities" };
            }
        }

        private static string Line(JsonObject o, string key, string where, string what)
        {
            string text = o.GetString(key)?.Trim();

            if (string.IsNullOrEmpty(text))
            {
                throw new ArgumentException(where + " needs " + key + " (" + what + ").");
            }

            if (text.IndexOfAny(new[] { '\r', '\n' }) >= 0)
            {
                throw new ArgumentException(where + ": " + key + " is one line.");
            }

            return text;
        }

        private static double AsNumber(object value, string refusal)
        {
            double number;

            if (value is double real)
            {
                number = real;
            }
            else if (value is long whole)
            {
                number = whole;
            }
            else if (value is int small)
            {
                number = small;
            }
            else
            {
                throw new ArgumentException(refusal);
            }

            if (double.IsNaN(number) || double.IsInfinity(number))
            {
                throw new ArgumentException(refusal);
            }

            return number;
        }

        private static double Number(JsonObject o, string key, string where, string what)
        {
            if (!o.ContainsKey(key))
            {
                throw new ArgumentException(where + " needs " + key + " (" + what + ").");
            }

            return AsNumber(o.Get(key), where + ": " + key + " is a number."); // not translated: what the MCP server and Remote read
        }

        private static GeoPoint2 Point(JsonObject o, string key, string where, string what)
        {
            if (!(o.Get(key) is JsonArray point))
            {
                throw new ArgumentException(where + " needs " + key + " (" + what + ") as [x, y].");
            }

            string bad = where + ": " + key + " is a point [x, y] of two numbers."; // not translated: what the MCP server and Remote read

            if (point.Count != 2)
            {
                throw new ArgumentException(bad);
            }

            return new GeoPoint2(AsNumber(point[0], bad), AsNumber(point[1], bad));
        }

        /// <summary>The indexes of the entities a spec names, or null for "all".</summary>
        private static List<int> Entities(JsonObject o, string key, string where, bool orAll = true)
        {
            object value = o.Get(key);

            if (value is string word && string.Equals(word.Trim(), "all", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            string bad =
                where // not translated: what the MCP server and Remote read
                + " needs "
                + key
                + ", the entities it works on as a list of indexes into the entities of the block, in the order get_block lists them from 0, as [0, 2]"
                + (orAll ? ", or \"all\"." : ".");

            if (!(value is JsonArray list) || (list.Count == 0 && orAll))
            {
                throw new ArgumentException(bad);
            }

            var indexes = new List<int>();

            foreach (object item in list)
            {
                double number = AsNumber(item, bad);

                if (number != Math.Floor(number) || number < 0.0 || number > int.MaxValue)
                {
                    throw new ArgumentException(bad);
                }

                indexes.Add((int)number);
            }

            return indexes;
        }

        private static SetSpec Set(JsonObject o, string key, string where)
        {
            if (!o.ContainsKey(key) || o.Get(key) == null)
            {
                return null;
            }

            string bad =
                where // not translated: what the MCP server and Remote read
                + ": "
                + key
                + " is {\"values\": [600, 700, 800]} or {\"minimum\": 600, \"maximum\": 1200, \"increment\": 100}.";

            if (!(o.Get(key) is JsonObject set))
            {
                throw new ArgumentException(bad);
            }

            CheckKeys(
                set,
                where + ", " + key + ",",
                set.ContainsKey("values") ? new[] { "values" } : new[] { "minimum", "maximum", "increment" }
            );

            if (set.ContainsKey("values"))
            {
                if (!(set.Get("values") is JsonArray values) || values.Count == 0)
                {
                    throw new ArgumentException(bad);
                }

                return new SetSpec { Values = values.Select(v => AsNumber(v, bad)).ToList() };
            }

            if (!set.ContainsKey("minimum") || !set.ContainsKey("maximum") || !set.ContainsKey("increment"))
            {
                throw new ArgumentException(bad);
            }

            var made = new SetSpec
            {
                Minimum = AsNumber(set.Get("minimum"), bad),
                Maximum = AsNumber(set.Get("maximum"), bad),
                Increment = AsNumber(set.Get("increment"), bad),
            };

            if (made.Minimum < 0.0 || made.Maximum <= made.Minimum || made.Increment <= 0.0)
            {
                throw new ArgumentException(
                    where + ": " + key + " needs a minimum of 0 or more, a maximum above it and an increment above 0."
                );
            }

            return made;
        }

        // ---- checking the spec against itself and the block ----

        private static void Check(Spec spec, int entityCount)
        {
            var labels = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var kinds = new Dictionary<string, ParameterKind>(StringComparer.OrdinalIgnoreCase);
            var properties = new List<string>();

            foreach (ParameterSpec p in spec.Parameters)
            {
                // Each name a parameter gives: its labels, and for a point parameter the two properties made of its label.
                var own = new List<string>();

                if (p.Label != null)
                {
                    own.Add(p.Label);
                }

                if (p.SecondLabel != null)
                {
                    own.Add(p.SecondLabel);
                }

                var names = new List<KeyValuePair<string, string>>();

                foreach (string label in own)
                {
                    names.Add(new KeyValuePair<string, string>(label, p.Where));
                }

                if (p.Kind == ParameterKind.Point)
                {
                    names.Add(
                        new KeyValuePair<string, string>(p.Label + " X", p.Where + " as its property " + p.Label + " X") // not translated: what the MCP server and Remote read
                    );
                    names.Add(
                        new KeyValuePair<string, string>(p.Label + " Y", p.Where + " as its property " + p.Label + " Y") // not translated: what the MCP server and Remote read
                    );
                }

                foreach (KeyValuePair<string, string> name in names)
                {
                    if (labels.TryGetValue(name.Key, out string earlier))
                    {
                        throw new ArgumentException(
                            p.Where
                                + " uses the name "
                                + name.Key
                                + ", which "
                                + earlier
                                + " uses already: every label is used once."
                        );
                    }

                    labels[name.Key] = name.Value;
                    kinds[name.Key] = p.Kind;
                }

                if (p.Kind == ParameterKind.Point)
                {
                    properties.Add(p.Label + " X");
                    properties.Add(p.Label + " Y");
                }
                else if (p.Kind != ParameterKind.Lookup)
                {
                    properties.AddRange(own);
                }

                CheckEntities(p.States?.SelectMany(s => s.Entities ?? new List<int>()), p.Where, entityCount);
            }

            CheckEntities(spec.Construction, "construction", entityCount);

            foreach (
                ParameterKind single in new[]
                {
                    ParameterKind.Visibility,
                    ParameterKind.Alignment,
                    ParameterKind.BasePoint,
                }
            )
            {
                if (spec.Parameters.Count(p => p.Kind == single) > 1)
                {
                    throw new ArgumentException(
                        "A block takes one "
                            + single.ToString().ToLowerInvariant()
                            + " parameter, as the Block Editor gives it one, and the spec has more."
                    );
                }
            }

            foreach (ParameterSpec p in spec.Parameters.Where(p => p.Kind == ParameterKind.Lookup))
            {
                foreach (string input in p.Inputs)
                {
                    if (kinds.TryGetValue(input, out ParameterKind unreadable) && unreadable == ParameterKind.Lookup)
                    {
                        throw new ArgumentException(
                            p.Where
                                + " reads "
                                + input
                                + ", a lookup parameter: a table of two lookup properties is made in the Block Editor."
                        );
                    }

                    if (!properties.Contains(input, StringComparer.OrdinalIgnoreCase))
                    {
                        throw new ArgumentException(
                            p.Where
                                + " reads the property "
                                + input
                                + ", which no parameter of the spec gives"
                                + (properties.Count == 0 ? "." : ": " + string.Join(", ", properties) + ".")
                        );
                    }
                }

                if (p.Inputs.Distinct(StringComparer.OrdinalIgnoreCase).Count() != p.Inputs.Count)
                {
                    throw new ArgumentException(p.Where + " reads a property twice: each input is listed once.");
                }
            }

            foreach (ActionSpec a in spec.Actions)
            {
                ParameterSpec follows = spec.Parameters.FirstOrDefault(p =>
                    string.Equals(p.Label, a.Parameter, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(p.SecondLabel, a.Parameter, StringComparison.OrdinalIgnoreCase)
                    || (
                        p.Kind == ParameterKind.Point
                        && (
                            string.Equals(p.Label + " X", a.Parameter, StringComparison.OrdinalIgnoreCase)
                            || string.Equals(p.Label + " Y", a.Parameter, StringComparison.OrdinalIgnoreCase)
                        )
                    )
                );

                if (follows == null)
                {
                    throw new ArgumentException(
                        a.Where
                            + " follows a parameter the spec has not"
                            + (labels.Count == 0 ? "." : ": the labels are " + string.Join(", ", labels.Keys) + ".")
                    );
                }

                a.Parameter = follows.Label;
                string takes = Takes(a.Kind, follows.Kind);

                if (takes != null)
                {
                    throw new ArgumentException(a.Where + ": " + takes);
                }

                CheckPoint(a, follows.Kind);

                if (a.Kind == ActionKind.Array && follows.Kind == ParameterKind.Xy && !a.RowSpacing.HasValue)
                {
                    throw new ArgumentException(
                        a.Where
                            + " needs rowSpacing (the distance from one row to the next), as it follows an xy parameter."
                    );
                }

                CheckEntities(a.Entities, a.Where, entityCount);
            }
        }

        /// <summary>Takes the word of the point an action follows to the one the writer goes by; null for the end point.</summary>
        private static void CheckPoint(ActionSpec a, ParameterKind parameter)
        {
            if (a.Point == null)
            {
                return;
            }

            string[] words =
                parameter == ParameterKind.Xy ? new[] { "start", "end", "xCorner", "yCorner" }
                : parameter == ParameterKind.Linear || parameter == ParameterKind.Polar ? new[] { "start", "end" }
                : new string[0];
            string word = words.FirstOrDefault(w => Normal(w) == Normal(a.Point));

            if (word == null)
            {
                throw new ArgumentException(
                    a.Where
                        + (
                            words.Length == 0
                                ? ": a point parameter has one point, so parameterPoint is not given."
                                : ": parameterPoint is " + string.Join(", ", words) + " for this parameter."
                        )
                );
            }

            a.Point = word == "end" ? null : word;
        }

        /// <summary>Why an action cannot follow a kind of parameter; null where it can.</summary>
        private static string Takes(ActionKind action, ParameterKind parameter)
        {
            switch (action)
            {
                case ActionKind.Move:
                    return
                        parameter == ParameterKind.Linear
                        || parameter == ParameterKind.Xy
                        || parameter == ParameterKind.Polar
                        || parameter == ParameterKind.Point
                        ? null
                        : CadTexts.Get("cmd.dynamic-block-maker.a-move-follows-a-linear-xy");
                case ActionKind.Scale:
                    return parameter == ParameterKind.Linear || parameter == ParameterKind.Polar
                        ? null
                        : CadTexts.Get("cmd.dynamic-block-maker.a-scale-follows-a-linear-or");
                case ActionKind.Stretch:
                    return
                        parameter == ParameterKind.Linear
                        || parameter == ParameterKind.Xy
                        || parameter == ParameterKind.Polar
                        ? null
                        : CadTexts.Get("cmd.dynamic-block-maker.a-stretch-follows-a-linear-xy");
                case ActionKind.PolarStretch:
                    return parameter == ParameterKind.Polar
                        ? null
                        : CadTexts.Get("cmd.dynamic-block-maker.a-polar-stretch-follows-a-polar");
                case ActionKind.Array:
                    return parameter == ParameterKind.Linear || parameter == ParameterKind.Xy
                        ? null
                        : CadTexts.Get("cmd.dynamic-block-maker.an-array-follows-a-linear-or");
                case ActionKind.Rotate:
                    return parameter == ParameterKind.Rotation
                        ? null
                        : CadTexts.Get("cmd.dynamic-block-maker.a-rotate-follows-a-rotation-parameter");
                default:
                    return parameter == ParameterKind.Flip
                        ? null
                        : CadTexts.Get("cmd.dynamic-block-maker.a-flip-follows-a-flip-parameter");
            }
        }

        private static void CheckEntities(IEnumerable<int> indexes, string where, int count)
        {
            if (indexes == null)
            {
                return;
            }

            foreach (int index in indexes)
            {
                if (index >= count)
                {
                    throw new ArgumentException(
                        where
                            + " names the entity "
                            + index.ToString(CultureInfo.InvariantCulture)
                            + ", but the block has "
                            + count.ToString(CultureInfo.InvariantCulture)
                            + (count == 1 ? " entity" : " entities")
                            + " (0 to "
                            + (count - 1).ToString(CultureInfo.InvariantCulture)
                            + ", as get_block lists them; attribute definitions are not counted)."
                    );
                }
            }
        }

        // ---- writing ----

        /// <summary>
        /// Writes the spec into a copy of the block's entities in a small drawing of its own first, so that a refusal of the library
        /// (a frame that holds no point of an entity, a value set that leaves out the block's own value) is told before the
        /// drawing is touched: a drawing takes an edit that fails back whole, and inside a group the whole group. A block the
        /// copy does not keep in order is written for real without it.
        /// </summary>
        private static bool Rehearse(DxfDatabase database, DxfBlockTableRecord block, Spec spec)
        {
            var scratch = new DxfDatabase("AC1032");
            var copy = new DxfBlockTableRecord { Name = block.Name, Origin = block.Origin };
            scratch.BlockTable.Add(copy);
            List<DxfEntity> content = block.Where(e => !e.IsErased).ToList();

            try
            {
                database.WblockCloneObjects(content, copy);
            }
            catch (Exception exception)
                when (exception is ArgumentException
                    || exception is NotSupportedException
                    || exception is InvalidOperationException
                )
            {
                GeometryHelperLog.Debug(
                    "CadDynamicBlockMaker: the block " + block.Name + " could not be rehearsed: " + exception.Message
                );
                return false;
            }

            List<DxfEntity> copied = EntitiesOf(copy);
            List<DxfEntity> own = EntitiesOf(block);

            if (copied.Count != own.Count || copied.Where((e, i) => e.GetType() != own[i].GetType()).Any())
            {
                return false;
            }

            Write(copy, spec, copied);
            WriteTable(copy, spec.Table, "The table"); // not translated: what the MCP server and Remote read
            return true;
        }

        /// <summary>Takes every parameter and action out of a block, the lookups first, which the parameters they read cannot leave before.</summary>
        private static void EraseAll(DxfBlockTableRecord block)
        {
            for (int guard = DxfBlockAuthoring.Elements(block).Count + 1; guard > 0; guard--)
            {
                List<DxfBlockElement> elements = DxfBlockAuthoring.Elements(block);

                if (elements.Count == 0)
                {
                    return;
                }

                DxfBlockElement next = elements.FirstOrDefault(e => e.Kind == DxfBlockElementKind.Lookup)
                    ?? elements.FirstOrDefault(e => e.Kind == DxfBlockElementKind.BlockTable)
                    ?? elements.FirstOrDefault(e => e.IsParameter)
                    ?? elements[0];
                DxfDynamicBlockWriter.Erase(block, next.Node);
            }

            throw new InvalidOperationException(
                "The parameters and actions of the block " + block.Name + " could not all be taken out." // not translated: what the MCP server and Remote read
            );
        }

        /// <summary>
        /// Makes a dynamic block a plain one, as AutoCAD's -BLOCK does to one it defines again: its parameters, its actions and
        /// its constraints taken out, and its INSERTs placing the block itself.
        /// </summary>
        internal static void MakePlain(DxfBlockTableRecord block)
        {
            if (!block.IsDynamicBlock)
            {
                return;
            }

            EraseAll(block);
            DxfBlockConstraints.Release(block);
            DropGraph(block);
            DxfDynamicBlockRepresentation.Release(block);
        }

        /// <summary>
        /// Takes the evaluation graph out of a block no parameter or action is left in: that of a constrained block holds a proxy
        /// node, which AutoCAD's AUDIT reports once the constraints it stands for are gone.
        /// </summary>
        internal static void DropGraph(DxfBlockTableRecord block)
        {
            if (DxfBlockAuthoring.Elements(block).Count > 0 || !block.IsDynamicBlock)
            {
                return;
            }

            if (DxfDynamicBlockWriter.NodeOf(block, "ACDB_DYNAMICBLOCKPROXYNODE") is DxfItem proxy)
            {
                block.File.RemoveRecord(proxy);
            }

            block.ExtensionDictionary.Remove("ACAD_ENHANCEDBLOCK");
        }

        /// <summary>Writes the parameters and actions of a spec into a block; an action or a lookup table may follow and read the parameters in <paramref name="made"/> and <paramref name="inputs"/>, those the block has already, beside those of the spec.</summary>
        private static void Write(
            DxfBlockTableRecord block,
            Spec spec,
            List<DxfEntity> entities,
            Dictionary<string, object> made = null,
            Dictionary<string, DxfBlockLookupInput> inputs = null
        )
        {
            double z = block.Origin.Z;
            GeoPoint3 Three(GeoPoint2 p) => new GeoPoint3(p.X, p.Y, z);
            made = made ?? new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            inputs = inputs ?? new Dictionary<string, DxfBlockLookupInput>(StringComparer.OrdinalIgnoreCase);
            Func<List<int>, List<DxfEntity>> pick = indexes =>
                indexes == null ? entities : indexes.Select(i => entities[i]).ToList();
            WriteConstraints(block, spec, entities);

            foreach (ParameterSpec p in spec.Parameters.Where(p => p.Kind != ParameterKind.Lookup))
            {
                Guarded(p.Where, entities, () =>
                {
                    string empty = p.Description ?? string.Empty;
                    string second = p.SecondDescription ?? string.Empty;
                    double length = (p.To - p.From).Length;
                    double offset = -0.1 * length;

                    switch (p.Kind)
                    {
                        case ParameterKind.Linear:
                            DxfBlockLinearParameter linear = block.AddLinearParameter(
                                p.Label,
                                empty,
                                Three(p.From),
                                Three(p.To),
                                offset,
                                p.Set?.ToSet(false)
                            );
                            made[p.Label] = linear;
                            inputs[p.Label] = DxfBlockLookupInput.Distance(linear);
                            break;
                        case ParameterKind.Polar:
                            DxfBlockPolarParameter polar = block.AddPolarParameter(
                                p.Label,
                                empty,
                                p.SecondLabel,
                                second,
                                Three(p.From),
                                Three(p.To),
                                offset,
                                p.Set?.ToSet(false),
                                p.SecondSet?.ToSet(true)
                            );
                            made[p.Label] = polar;
                            made[p.SecondLabel] = polar;
                            inputs[p.Label] = DxfBlockLookupInput.Distance(polar);
                            inputs[p.SecondLabel] = DxfBlockLookupInput.Angle(polar);
                            break;
                        case ParameterKind.Xy:
                            DxfBlockXYParameter xy = block.AddXYParameter(
                                p.Label,
                                empty,
                                p.SecondLabel,
                                second,
                                Three(p.From),
                                Three(p.To),
                                p.Set?.ToSet(false),
                                p.SecondSet?.ToSet(false)
                            );
                            made[p.Label] = xy;
                            made[p.SecondLabel] = xy;
                            inputs[p.Label] = DxfBlockLookupInput.X(xy);
                            inputs[p.SecondLabel] = DxfBlockLookupInput.Y(xy);
                            break;
                        case ParameterKind.Point:
                            DxfBlockPointParameter point = block.AddPointParameter(p.Label, empty, Three(p.From));
                            made[p.Label] = point;
                            inputs[p.Label + " X"] = DxfBlockLookupInput.X(point);
                            inputs[p.Label + " Y"] = DxfBlockLookupInput.Y(point);
                            break;
                        case ParameterKind.Rotation:
                            DxfBlockRotationParameter rotation = block.AddRotationParameter(
                                p.Label,
                                empty,
                                Three(p.From),
                                p.Radius,
                                p.Angle * RadiansPerDegree,
                                p.Set?.ToSet(true)
                            );
                            made[p.Label] = rotation;
                            inputs[p.Label] = DxfBlockLookupInput.Angle(rotation);
                            break;
                        case ParameterKind.Flip:
                            made[p.Label] = block.AddFlipParameter(p.Label, empty, Three(p.From), Three(p.To));
                            break;
                        case ParameterKind.Alignment:
                            block.AddAlignmentParameter(Three(p.From), Three(p.To));
                            break;
                        case ParameterKind.BasePoint:
                            block.AddBasePointParameter(Three(p.From));
                            break;
                        default:
                            block.AddVisibilityParameter(
                                p.Label,
                                empty,
                                Three(p.From),
                                p.States.Select(s => new DxfBlockVisibilityState(s.Name, pick(s.Entities))).ToList()
                            );
                            break;
                    }

                    SetOptions(block, p, Three);
                });
            }

            foreach (ActionSpec a in spec.Actions)
            {
                Guarded(a.Where, entities, () =>
                {
                    object parameter = made[a.Parameter];
                    List<DxfEntity> chosen = pick(a.Entities);

                    switch (a.Kind)
                    {
                        case ActionKind.Move:
                            if (parameter is DxfBlockLinearParameter moveLinear)
                            {
                                block.AddMoveAction(moveLinear, chosen, a.Multiplier, a.AngleOffset * RadiansPerDegree);
                            }
                            else if (parameter is DxfBlockXYParameter moveXy)
                            {
                                block.AddMoveAction(moveXy, chosen, a.Multiplier, a.AngleOffset * RadiansPerDegree);
                            }
                            else if (parameter is DxfBlockPolarParameter movePolar)
                            {
                                block.AddMoveAction(movePolar, chosen, a.Multiplier, a.AngleOffset * RadiansPerDegree);
                            }
                            else
                            {
                                block.AddMoveAction(
                                    (DxfBlockPointParameter)parameter,
                                    chosen,
                                    a.Multiplier,
                                    a.AngleOffset * RadiansPerDegree
                                );
                            }

                            Follow(block, a.Point);
                            break;
                        case ActionKind.Scale:
                            if (parameter is DxfBlockPolarParameter scalePolar)
                            {
                                block.AddScaleAction(scalePolar, chosen);
                            }
                            else
                            {
                                block.AddScaleAction((DxfBlockLinearParameter)parameter, chosen);
                            }

                            break;
                        case ActionKind.Stretch:
                            AddStretch(
                                block,
                                parameter,
                                a.Corner,
                                a.Opposite,
                                a.Polygon,
                                chosen,
                                a.Multiplier,
                                a.AngleOffset * RadiansPerDegree
                            );
                            Follow(block, a.Point);
                            break;
                        case ActionKind.PolarStretch:
                            if (a.Polygon != null)
                            {
                                block.AddPolarStretchWithin(
                                    (DxfBlockPolarParameter)parameter,
                                    a.Polygon,
                                    chosen,
                                    Array.Empty<DxfEntity>()
                                );
                            }
                            else
                            {
                                block.AddPolarStretchAction(
                                    (DxfBlockPolarParameter)parameter,
                                    a.Corner,
                                    a.Opposite,
                                    chosen,
                                    Array.Empty<DxfEntity>()
                                );
                            }

                            break;
                        case ActionKind.Array:
                            if (parameter is DxfBlockLinearParameter arrayLinear)
                            {
                                block.AddArrayAction(arrayLinear, chosen, a.Spacing);
                            }
                            else
                            {
                                block.AddArrayAction(
                                    (DxfBlockXYParameter)parameter,
                                    chosen,
                                    a.Spacing,
                                    a.RowSpacing.Value
                                );
                            }

                            break;
                        case ActionKind.Rotate:
                            block.AddRotateAction((DxfBlockRotationParameter)parameter, chosen);
                            break;
                        default:
                            block.AddFlipAction((DxfBlockFlipParameter)parameter, chosen);
                            break;
                    }
                });
            }

            foreach (ParameterSpec p in spec.Parameters.Where(p => p.Kind == ParameterKind.Lookup))
            {
                Guarded(p.Where, entities, () =>
                {
                    // Flips, states, lists, texts and the settings of the lookup column are written as BLOOKUPTABLE writes them.
                    if (
                        p.ReverseLookup == false
                        || p.Unmatched != null
                        || p.Inputs.Any(i => !inputs.ContainsKey(i))
                        || p.Rows.Any(r => r.Values.Any(v => !(v is double || v is long || v is int)))
                    )
                    {
                        AddTabled(block, p, Three(p.From));
                    }
                    else
                    {
                        List<DxfBlockLookupInput> columns = p.Inputs.Select(i => inputs[i]).ToList();
                        List<DxfBlockLookupRow> rows = p
                            .Rows.Select(r => new DxfBlockLookupRow(
                                r.Label,
                                r.Values.Select(
                                        (v, i) =>
                                        {
                                            double n = AsNumber(v, "The values of a row are numbers."); // not translated: what the MCP server and Remote read
                                            return columns[i].IsAngle ? n * RadiansPerDegree : n;
                                        }
                                    )
                                    .ToArray()
                            ))
                            .ToList();
                        block.AddLookupParameter(p.Label, p.Description ?? string.Empty, Three(p.From), columns, rows);
                    }

                    SetOptions(block, p, Three);
                });
            }

            // Last: the grips and their cycling go by every parameter written, and construction geometry is what any of them holds.
            foreach (ParameterSpec p in spec.Parameters.Where(p => p.Grips.HasValue))
            {
                Guarded(p.Where, entities, () =>
                    DxfDynamicBlockWriter.SetGripCount(
                        DxfBlockAuthoring
                            .Elements(block)
                            .First(e => e.IsParameter && e.Labels.Count > 0 && e.Labels[0] == p.Label),
                        p.Grips.Value
                    )
                );
            }

            if (spec.Cycling != null)
            {
                Guarded("cycling", entities, () => Cycle(block, spec.Cycling));
            }

            if (spec.Converts)
            {
                foreach (DxfEntity entity in pick(spec.Construction))
                {
                    CadConstructionGeometry.Convert(entity);
                }
            }
        }

        /// <summary>The grips named made the ones insertion cycles through, in the order named, as BCYCLEORDER's dialog leaves them.</summary>
        private static void Cycle(DxfBlockTableRecord block, IReadOnlyList<string> names)
        {
            CadCycleOrderRequest request = CadCycleOrderRequest.Of(block.Name, DxfBlockAuthoring.Elements(block));
            string unknown = request.Choose(names);

            if (unknown != null)
            {
                throw new InvalidOperationException(
                    "The block has no grip " // not translated: what the MCP server and Remote read
                        + unknown
                        + " to name once. Grips: "
                        + string.Join(", ", request.Rows.Select(r => r.Name))
                );
            }

            request.Write(block);
        }

        /// <summary>A stretch of a linear, an XY or a polar parameter, its frame a rectangle of two corners or, where a polygon is given, the polygon.</summary>
        internal static void AddStretch(
            DxfBlockTableRecord block,
            object parameter,
            GeoPoint2 corner,
            GeoPoint2 opposite,
            IReadOnlyList<GeoPoint2> polygon,
            IEnumerable<DxfEntity> entities,
            double multiplier,
            double offset
        )
        {
            switch (parameter)
            {
                case DxfBlockLinearParameter linear when polygon != null:
                    block.AddStretchWithin(linear, polygon, entities, multiplier, offset);
                    break;
                case DxfBlockLinearParameter linear:
                    block.AddStretchAction(linear, corner, opposite, entities, multiplier, offset);
                    break;
                case DxfBlockXYParameter xy when polygon != null:
                    block.AddStretchWithin(xy, polygon, entities, multiplier, offset);
                    break;
                case DxfBlockXYParameter xy:
                    block.AddStretchAction(xy, corner, opposite, entities, multiplier, offset);
                    break;
                case DxfBlockPolarParameter polar when polygon != null:
                    block.AddStretchWithin(polar, polygon, entities, multiplier, offset);
                    break;
                case DxfBlockPolarParameter polar:
                    block.AddStretchAction(polar, corner, opposite, entities, multiplier, offset);
                    break;
            }
        }

        /// <summary>Ties the action just added to the point of its parameter a word names (start, xCorner, yCorner); null leaves it at the end point.</summary>
        internal static void Follow(DxfBlockTableRecord block, string point)
        {
            if (point == null)
            {
                return;
            }

            DxfBlockAuthoring.SetFollowedPoint(
                DxfBlockAuthoring.Elements(block).Last(e => !e.IsParameter),
                point != "xCorner",
                point != "yCorner"
            );
        }

        /// <summary>The flags and the label's place of the parameter just added, where the spec gives them.</summary>
        private static void SetOptions(DxfBlockTableRecord block, ParameterSpec p, Func<GeoPoint2, GeoPoint3> three)
        {
            if (!p.Chain.HasValue && !p.Show.HasValue && !p.LabelAt.HasValue)
            {
                return;
            }

            DxfBlockElement element = DxfBlockAuthoring.Elements(block).Last(e => e.IsParameter);

            if (p.Chain.HasValue)
            {
                DxfBlockAuthoring.SetChainActions(element, p.Chain.Value);
            }

            if (p.Show.HasValue)
            {
                DxfBlockAuthoring.SetShowProperties(element, p.Show.Value);
            }

            if (p.LabelAt.HasValue)
            {
                DxfBlockAuthoring.SetLocation(element, three(p.LabelAt.Value));
            }
        }

        /// <summary>Runs one call of the library, whose refusal (an argument it cannot take, a combination AutoCAD 2021 worked out wrongly) becomes a sentence that names the parameter or action.</summary>
        private static void Guarded(string where, List<DxfEntity> entities, Action call)
        {
            try
            {
                call();
            }
            catch (Exception exception)
                when (exception is ArgumentException
                    || exception is NotSupportedException
                    || exception is InvalidOperationException
                )
            {
                string said = Said(exception.Message, entities);

                // A refusal of the spec's own names the parameter already.
                throw new InvalidOperationException(
                    said.StartsWith(where, StringComparison.Ordinal) ? said : where + " is refused: " + said, // not translated: what the MCP server and Remote read
                    exception
                );
            }
        }

        /// <summary>
        /// A message of the library as the spec's reader should read it: the entities it names by handle named by the index the spec
        /// gave them (the handles of the copy the spec was tried out on mean nothing to the reader), and the parameter name and actual
        /// value .NET adds to an argument's message left off.
        /// </summary>
        private static string Said(string message, List<DxfEntity> entities)
        {
            string text = Regex.Replace(message, @"\r?\n(Parameter name|Actual value was)[^\r\n]*", string.Empty);
            text = Regex.Replace(text, @" \((Parameter '[^']*'|Actual value was [^)]*)\)", string.Empty);

            // One pass: a handle is replaced by an index once, so that an index written cannot be taken for a handle again.
            var indexes = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < entities.Count; i++)
            {
                indexes[entities[i].Handle] = i;
            }

            text = Regex.Replace(text, @"\bentity ([0-9A-Fa-f]+)\b", m =>
                indexes.TryGetValue(m.Groups[1].Value, out int index)
                    ? "entity " + index.ToString(CultureInfo.InvariantCulture) // not translated: what the MCP server and Remote read
                    : m.Value
            );

            return text.TrimEnd();
        }

        /// <summary>Works out anew the anonymous blocks that INSERTs of a block already dynamic place, from the block as it is now; a block the library does not work out keeps them as they were.</summary>
        private static void UpdateAnonymous(DxfBlockTableRecord block)
        {
            try
            {
                DxfDynamicBlockRepresentation.UpdateAnonymous(block);
            }
            catch (NotSupportedException exception)
            {
                GeometryHelperLog.Debug(
                    "CadDynamicBlockMaker: the anonymous blocks of "
                        + block.Name
                        + " were left as they were: "
                        + exception.Message
                );
            }
        }
    }
}
