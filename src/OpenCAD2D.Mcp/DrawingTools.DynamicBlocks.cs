using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using ModelContextProtocol.Server;
using OpenCAD2D.Remote;

namespace OpenCAD2D.Mcp
{
    /// <summary>The tools of dynamic blocks: one made from a plain block, and the properties of an INSERT of one, set to a value and put back to the block's own.</summary>
    internal sealed partial class DrawingTools
    {
        /// <summary>The word an app announces when it takes the <c>set_dynamic_property</c> and <c>reset_block</c> edits.</summary>
        private const string DynamicBlocksFeature = "dynamicBlocks";

        /// <summary>The word an app announces when it takes the <c>make_dynamic</c> edit.</summary>
        private const string MakeDynamicFeature = "makeDynamic";

        [McpServerTool(
            Name = "define_dynamic_block",
            ReadOnly = false,
            Destructive = true,
            Idempotent = false,
            OpenWorld = false
        )]
        [Description(
            "Makes a block of the drawing dynamic from a list of parameters and a list of actions, as AutoCAD's Block Editor does by hand (BPARAMETER, BACTION, BVSTATE): the block, defined with define_block, gets its parameters, each an object kind, label and points, and the actions that follow them, each an object naming the parameter by its label and the entities it works on. Every block reference of the block already placed becomes dynamic, and so does each one placed later, with the properties get_dynamic_properties lists and set_dynamic_property sets. Millimetres and points [x, y] in the block's own coordinates, angles in degrees. A value set is {\"values\": [600, 700, 800]} or {\"minimum\": 600, \"maximum\": 1200, \"increment\": 100}. PARAMETERS (label is the name of the property): linear {kind, label, from, to, valueSet?} a distance from a base point to an end point; polar {kind, label, angleLabel, from, to, valueSet?, angleValueSet?} a distance and an angle; xy {kind, label, yLabel, from, to, valueSet?, yValueSet?} a distance along x and one along y; point {kind, label, at} a position, whose properties are the label with \" X\" and \" Y\" after it; rotation {kind, label, at, radius, angle?, valueSet?} an angle about at, its grip radius away, angle the block's own (0); flip {kind, label, from, to} a mirror about the line; alignment {kind, at, to} and basePoint {kind, at}, which give no property; visibility {kind, label, at, states: [{name, entities}]} the entities each state shows, the first state the one the block is kept in; lookup {kind, label, at, inputs: [labels of the properties it reads], rows: [{label, values}], reverseLookup?, unmatched?} named sizes, a value for each input in a row, an angle in degrees, its lookup action part of it; a value is a number or a list of numbers, [150, 200], each of which the row holds for; reverseLookup false makes the property read only, unmatched is what it shows where no row fits (Custom). An input may be a flip (\"Flipped\", \"Not flipped\") or a visibility parameter (a state). Each labelled parameter also takes description? (yDescription? of xy, angleDescription? of polar), showProperties? (false keeps it out of Properties), labelAt? [x, y], grips? (the number of grips, as BGRIPSET: 0, 1 or 2 of linear and polar, 0, 1, 2 or 4 of xy, 0 or 1 of the others), and linear, polar, xy, point and rotation chainActions?. ACTIONS {kind, parameter, entities, ...}: move (of a linear, xy, polar or point parameter), scale (linear), stretch (linear, xy or polar, with frame, a rectangle [x1, y1, x2, y2] or a crossing polygon [[x, y], ...] in the block's coordinates: the points of the entities inside it move, so an entity across it stretches), polarStretch (polar, with frame), array (linear, with spacing; xy, with spacing along x and rowSpacing), rotate (rotation), flip (flip). move and stretch also take parameterPoint?, the point followed: end (the default) or start, and of an xy parameter xCorner (x of the end, y of the start) or yCorner (x of the start, y of the end); multiplier? and angleOffset? (degrees). entities are indexes into the entities of the block from 0, in the order get_block lists them (attribute definitions are not counted), as [0, 2], or \"all\". A door whose Width takes 600 to 1 200 in steps of 100, its right edge, bottom and top (entities 0, 1 and 2) stretching with it: parameters [{\"kind\": \"linear\", \"label\": \"Width\", \"from\": [0, 0], \"to\": [900, 0], \"valueSet\": {\"minimum\": 600, \"maximum\": 1200, \"increment\": 100}}], actions [{\"kind\": \"stretch\", \"parameter\": \"Width\", \"entities\": [0, 1, 2], \"frame\": [850, -10, 950, 60]}]. The answer is the properties the block references show and the block as get_block describes it (its parameters and actions in order). Refused, with nothing changed: a block the drawing has not, a layout, an anonymous block, an external reference or a block of one, a drawing older than AutoCAD 2010, the Block Editor or REFEDIT open in the app, a block that is dynamic already unless replace is true (then its parameters and actions are taken out and these put in their place, the block references worked out again), a kind or a label missing, a key an object does not take (keys are case-sensitive: a misspelt valueSet is refused, not dropped) or a member that is the wrong kind of value, a label used twice (a point parameter also gives its label with \" X\" and \" Y\"), an action naming a parameter the spec has not or one it cannot follow (a rotate of a linear parameter), an entity index the block has not, a frame of neither shape, a lookup reading a property no parameter gives or a lookup's, a stretch frame that holds no point of an entity it stretches, a value set that leaves out the block's own value, and the limits of the evaluation of such a block (a flip that mirrors a part of what another action or parameter works on where the order of the two tells (a move across the reflection line), two flips of one entity whose lines are neither the same nor at a right angle, an arc a stretch holds by one end and a flip mirrors, an attribute definition a flip would turn over, a rotate or scale of an entity a stretch or move holds). CONSTRAINTS and CONSTRAINT PARAMETERS (BCPARAMETER) and USER PARAMETERS come in constraints, constraintParameters and userParameters; with any of them parameters may be left out. A reference names an entity by its index and a part: {\"entity\": 0} the entity itself (a line to hold level, a circle for radial), {\"entity\": 0, \"at\": \"start\"|\"end\"|\"middle\" (of a line or an arc)|\"centre\"}, {\"entity\": 0, \"vertex\": 1} and {\"entity\": 0, \"segment\": 0} of a polyline. A constraint is {type, on}: coincident, horizontal, vertical, parallel, perpendicular, collinear, equal, tangent, concentric or fix, horizontal and vertical of a line, a segment or two points. A constraint parameter is {type: horizontal|vertical|aligned|angular|radial|diameter, name, on: [two points; vertex, from and to of an angle; an arc or circle], expression? (a number or \"Gap*2\", which moves the geometry; degrees for an angle), offset? (the dimension line's distance; 10 of an angle where left out, whose arc stands off its vertex), grips? (0, 1 = the default, or 2), valueSet? (of an angle, in degrees within a turn), description?, showProperties?}. A user parameter is {type: real|distance|area|volume|angle|string, name, value (number or expression), description?, showProperties?}. Each constraint parameter and user parameter is a property of the block references, set by its name. A plate whose width is Width: constraints [{\"type\": \"horizontal\", \"on\": [{\"entity\": 0, \"segment\": 0}]}], constraintParameters [{\"type\": \"horizontal\", \"name\": \"Width\", \"on\": [{\"entity\": 0, \"vertex\": 0}, {\"entity\": 0, \"vertex\": 1}]}]."
        )]
        public DynamicBlockMadeResult DefineDynamicBlock(
            [Description(
                "The name of a block of the drawing (list_blocks), a plain one or with replace a dynamic one."
            )]
                string block,
            [Description(
                "The parameters, a list of objects {kind, label, ...} as the description sets out: linear, polar, xy, point, rotation, flip, alignment, basePoint, visibility or lookup. Left out for a block of constraints and their parameters alone."
            )]
                System.Text.Json.Nodes.JsonObject[] parameters = null,
            [Description(
                "The actions, a list of objects {kind, parameter, entities, ...}: move, scale, stretch, polarStretch, array, rotate or flip; none for a block of visibility and lookup parameters alone."
            )]
                System.Text.Json.Nodes.JsonObject[] actions = null,
            [Description(
                "Entities made construction geometry, as BCONSTRUCTION's Convert, indexes as in actions: drawn in the Block Editor only, by no block reference."
            )]
                int[] construction = null,
            [Description(
                "Names of the grips Ctrl goes through while INSERT drags the block, in order, as BCYCLEORDER: a parameter's label, or with several grips \"label start\", \"label end\", \"label corner 1\". The others do not cycle; left out, those of linear, polar, xy and point parameters do."
            )]
                string[] cycling = null,
            [Description(
                "A block properties table, in the form get_block gives it: {columns: [property names], rows: [[a value each]], mustMatch?, unmatched?: {column: value}, location?: [x, y], name?}; numbers in the block's units, angles in degrees."
            )]
                System.Text.Json.Nodes.JsonObject table = null,
            [Description(
                "True to take the parameters and actions of a block that is dynamic already out and put these in their place; false refuses such a block."
            )]
                bool replace = false,
            [Description("Geometric constraints, a list of {type, on: [references]} as the description sets out.")]
                System.Text.Json.Nodes.JsonObject[] constraints = null,
            [Description("Constraint parameters, a list of {type, name, on, ...} as the description sets out.")]
                System.Text.Json.Nodes.JsonObject[] constraintParameters = null,
            [Description("User parameters, a list of {type, name, value, ...} as the description sets out.")]
                System.Text.Json.Nodes.JsonObject[] userParameters = null
        ) => _session.Run("define_dynamic_block", true, drawing =>
            {
                string label = RecordName(block, "block");

                var held = new[] { constraints, constraintParameters, userParameters };

                if (held.Any(list => list != null && list.Any(item => item == null)))
                {
                    throw new ArgumentException("A constraint or a user parameter is an object, not null.");
                }

                bool constrained = held.Any(list => list != null && list.Length > 0);
                parameters = parameters ?? new System.Text.Json.Nodes.JsonObject[0];

                if ((parameters.Length == 0 && !constrained) || parameters.Any(p => p == null))
                {
                    throw new ArgumentException(
                        "Give the parameters of the block as a list of objects {kind, label, ...}: the description of define_dynamic_block sets them out."
                    );
                }

                if (actions != null && actions.Any(a => a == null))
                {
                    throw new ArgumentException("An action is an object {kind, parameter, entities, ...}, not null.");
                }

                string spec =
                    "{\"parameters\": ["
                    + string.Join(", ", parameters.Select(p => p.ToJsonString()))
                    + "], \"actions\": ["
                    + string.Join(
                        ", ",
                        (actions ?? new System.Text.Json.Nodes.JsonObject[0]).Select(a => a.ToJsonString())
                    )
                    + "]"
                    + (
                        construction == null
                            ? string.Empty
                            : ", \"construction\": " + System.Text.Json.JsonSerializer.Serialize(construction)
                    )
                    + (
                        cycling == null
                            ? string.Empty
                            : ", \"cycling\": " + System.Text.Json.JsonSerializer.Serialize(cycling)
                    )
                    + (table == null ? string.Empty : ", \"table\": " + table.ToJsonString())
                    + List("constraints", constraints)
                    + List("constraintParameters", constraintParameters)
                    + List("userParameters", userParameters)
                    + "}";
                IReadOnlyList<string> properties = MakeDynamic(
                    drawing,
                    "make_dynamic",
                    new CadMakeArgs().Set("block", label).Set("spec", spec).Set("replace", replace),
                    MakeDynamicFeature
                );
                BlockSlice made = drawing.BlockPage(label, 0, 1);
                return new DynamicBlockMadeResult
                {
                    Block = made?.Block.Name ?? label,
                    Properties = properties,
                    Dynamic = made == null ? null : DynamicRow(made.Dynamic),
                };
            });

        [McpServerTool(
            Name = "get_dynamic_properties",
            ReadOnly = true,
            Destructive = false,
            Idempotent = true,
            OpenWorld = false
        )]
        [Description(
            "The properties of a block reference that places a dynamic block, as the Custom group of the Properties palette lists them: for each its name (Width, Angle1, Visibility1), its value (a number in millimetres, or in degrees for an angle, or the text of a visibility state, a lookup's label or a flip's state), its units (Distance, Angular, NoUnits), whether it is read only, the texts allowed (a visibility state, a lookup label, a flip's two states) and, for a number the block restricts, its value set (a list, or a minimum, maximum and increment), to which a value set with set_dynamic_property is taken. The handle is of an INSERT of a dynamic block (get_block shows whether a block is dynamic); a handle the drawing has not, an object that is not an INSERT and an INSERT of a block with no parameters are refused. block is the name of the dynamic block, not the anonymous *U block the INSERT's current values are kept in."
        )]
        public DynamicPropertiesResult GetDynamicProperties(
            [Description("The handle of the block reference.")] string handle
        ) => _session.Run("get_dynamic_properties", false, drawing =>
            {
                (string liveHandle, DxfBlockReference insert) = DynamicInserts(drawing, new[] { Handle(handle) })[0];
                DxfBlockTableRecord definition = insert.DynamicBlockTableRecord;
                CadDynamicBlockInfo info = CadDynamicBlocks.Describe(definition);
                var rows = new List<DynamicPropertyRow>();

                foreach (
                    KeyValuePair<
                        CadPropertyRow,
                        DxfDynamicBlockReferenceProperty
                    > entry in CadDynamicBlocks.CustomProperties(insert, radians =>
                        Degrees(radians).ToString(CultureInfo.InvariantCulture)
                    )
                )
                {
                    CadPropertyRow row = entry.Key;
                    DxfDynamicBlockReferenceProperty property = entry.Value;
                    bool angle = property.UnitsType == DxfDynamicBlockReferencePropertyUnitsType.Angular;
                    rows.Add(
                        new DynamicPropertyRow
                        {
                            Name = row.Label,
                            Value = property.Value is double number
                                ? (object)EntityDescriber.R(angle ? Degrees(number) : number)
                                : row.Value,
                            Units = property.UnitsType.ToString(),
                            ReadOnly = row.IsReadOnly,
                            Allowed = row.Choices,
                            ValueSet = ValueSetOf(info, row.Label, angle),
                        }
                    );
                }

                return new DynamicPropertiesResult
                {
                    Handle = liveHandle,
                    Block = definition.Name,
                    Properties = rows,
                };
            });

        [McpServerTool(
            Name = "set_dynamic_property",
            ReadOnly = false,
            Destructive = false,
            Idempotent = true,
            OpenWorld = false
        )]
        [Description(
            "Sets one property of block references that place a dynamic block, as typing it in the Custom group of the Properties palette does: name is the property's name as get_dynamic_properties lists it (Width, Angle1, Visibility1), value is typed as the palette takes it: a distance as a number in millimetres, an angle in degrees, a visibility state or a lookup label by its name, a flip by the name of its state or 0 or 1. A number is taken to the parameter's value set, as AutoCAD takes it: a Width whose values are 600 to 1200 in steps of 100 given 1130 becomes 1100. The block is worked out again, so its geometry follows (a stretch moves its edges, a visibility state hides the other states' geometry, a lookup sets the Width and Height of its row). A handle the drawing has not, an object that is not an INSERT, an INSERT of a block that is not dynamic, a property no block reference has, a read-only property, a name no state or label of the property has, a value that is not a number and a block reference on a locked layer are refused, and a refused call changes nothing. One undo step."
        )]
        public ChangedResult SetDynamicProperty(
            [Description(
                "Handles of the block references, as [\"2F\"]: each places a dynamic block with the property."
            )]
                string[] handles,
            [Description("The name of the property, as get_dynamic_properties lists it.")] string name,
            [Description("The value, typed as the Properties palette takes it.")] string value
        ) => _session.Run("set_dynamic_property", true, drawing =>
            {
                List<string> list = Handles(handles);

                if (string.IsNullOrWhiteSpace(name))
                {
                    throw new ArgumentException(
                        "Give the name of the property: get_dynamic_properties lists the ones a block reference has."
                    );
                }

                if (value == null)
                {
                    throw new ArgumentException("Give the value of the property.");
                }

                DynamicInserts(drawing, list);
                IReadOnlyList<string> changed;

                try
                {
                    changed = MakeDynamic(
                        drawing,
                        "set_dynamic_property",
                        new CadMakeArgs().Set("handles", list.ToArray()).Set("name", name).Set("value", value)
                    );
                }
                catch (Exception exception)
                    when ((exception is InvalidOperationException || exception is CadRemoteException)
                        && exception.Message.Contains("No dynamic block selected has the property")
                    )
                {
                    throw new ArgumentException(
                        exception.Message + " get_dynamic_properties lists the names.",
                        exception
                    );
                }

                return Reshaped(drawing, changed);
            });

        [McpServerTool(
            Name = "reset_block",
            ReadOnly = false,
            Destructive = false,
            Idempotent = true,
            OpenWorld = false
        )]
        [Description(
            "Puts every dynamic property of block references that place a dynamic block back to the block's own values, as RESETBLOCK does: each places its dynamic block again as it is defined (a Width set to 1100 goes back to 900, a visibility state to the block's first), keeping its position, scale, rotation and the words of its attributes (an attribute whose definition has Lock position goes back to its place in the block). A handle the drawing has not, an object that is not an INSERT, an INSERT of a block that is not dynamic and a block reference on a locked layer are refused, and a refused call changes nothing. One undo step."
        )]
        public ChangedResult ResetBlock(
            [Description("Handles of the block references, as [\"2F\"]: each places a dynamic block.")] string[] handles
        ) => _session.Run("reset_block", true, drawing =>
            {
                List<string> list = Handles(handles);
                DynamicInserts(drawing, list);
                IReadOnlyList<string> changed = MakeDynamic(
                    drawing,
                    "reset_block",
                    new CadMakeArgs().Set("handles", list.ToArray())
                );
                return Reshaped(drawing, changed);
            });

        // What a change of dynamic blocks answers, with what the reshaped blocks left out.
        private static ChangedResult Reshaped(IDrawingBackend drawing, IReadOnlyList<string> changed)
        {
            IReadOnlyList<string> said = Editing(drawing).MadeNotices;
            return new ChangedResult
            {
                Changed = changed.Count,
                Handles = changed,
                Notices = said.Count > 0 ? said : null,
            };
        }

        // A list of objects as a member of the spec; nothing where it is left out.
        private static string List(string key, System.Text.Json.Nodes.JsonObject[] items) =>
            items == null
                ? string.Empty
                : ", \"" + key + "\": [" + string.Join(", ", items.Select(i => i.ToJsonString())) + "]";

        /// <summary>The block references of the handles with their handles in the drawing (an INSERT read from the app carries the handle of its read copy), each an INSERT of a dynamic block; refused, in words, for a handle the drawing has not, an object of another kind and a block that is not dynamic.</summary>
        private static List<(string Handle, DxfBlockReference Insert)> DynamicInserts(
            IDrawingBackend drawing,
            IReadOnlyList<string> handles
        )
        {
            IReadOnlyList<EntityRef> found = Q(drawing).FindAll(handles);
            var inserts = new List<(string Handle, DxfBlockReference Insert)>();

            foreach (string handle in handles)
            {
                EntityRef item = found.FirstOrDefault(e =>
                    string.Equals(e.Handle, handle, StringComparison.OrdinalIgnoreCase)
                )
                    ?? throw new ArgumentException(
                        "The drawing "
                            + drawing.Name
                            + " has no object "
                            + handle
                            + ": query_entities lists the handles."
                    );

                if (!(item.Entity is DxfBlockReference insert))
                {
                    throw new ArgumentException(
                        "The object " + item.Handle + " is a " + item.Entity.DxfName + ", not an INSERT."
                    );
                }

                if (!CadDynamicBlocks.IsDynamic(insert))
                {
                    throw new ArgumentException(
                        "The block reference "
                            + item.Handle
                            + " places the block "
                            + insert.Name
                            + ", which is not a dynamic block: get_block shows the parameters of one that is."
                    );
                }

                inserts.Add((item.Handle, insert));
            }

            return inserts;
        }

        /// <summary>Makes an edit of dynamic blocks in the drawing, or in the app, which an app of an older version cannot do.</summary>
        private static IReadOnlyList<string> MakeDynamic(
            IDrawingBackend drawing,
            string what,
            CadMakeArgs args,
            string feature = DynamicBlocksFeature
        )
        {
            IDrawingEditing editing = Editing(drawing);

            if (drawing is RemoteBackend && !editing.MakesInApp(feature))
            {
                throw new InvalidOperationException(
                    "The app is of a version that does not "
                        + (feature == MakeDynamicFeature ? "make blocks dynamic" : "change dynamic blocks")
                        + ": update OpenCAD2D, or work on the drawing as a file."
                );
            }

            return editing.Make(what, args);
        }

        /// <summary>The value set of the property a parameter of the definition gives under a label, in degrees for an angle; null where the parameter takes any value or the definition is not known.</summary>
        private static ValueSetRow ValueSetOf(CadDynamicBlockInfo info, string label, bool angle)
        {
            if (info == null)
            {
                return null;
            }

            foreach (CadDynamicParameterInfo parameter in info.Parameters)
            {
                for (int i = 0; i < parameter.Labels.Count && i < parameter.ValueSets.Count; i++)
                {
                    if (parameter.Labels[i] == label)
                    {
                        return RowOfSet(parameter.ValueSets[i], angle);
                    }
                }
            }

            return null;
        }

        private static ValueSetRow RowOfSet(DxfBlockParameterValueSet set, bool angle)
        {
            if (set == null)
            {
                return null;
            }

            Func<double, double> unit = v => EntityDescriber.R(angle ? Degrees(v) : v);

            return set.Values.Count > 0
                ? new ValueSetRow { Values = set.Values.Select(unit).ToList() }
                : new ValueSetRow
                {
                    Minimum = unit(set.Minimum),
                    Maximum = unit(set.Maximum),
                    Increment = unit(set.Increment),
                };
        }

        /// <summary>The parameters and actions of a definition as <c>get_block</c> gives them; null for a block that is not dynamic.</summary>
        private static DynamicBlockRow DynamicRow(DxfBlockTableRecord block)
        {
            CadDynamicBlockInfo info = CadDynamicBlocks.Describe(block);

            if (info == null && block.GeometricConstraints.Count == 0)
            {
                return null;
            }

            info = info
                ?? new CadDynamicBlockInfo(block.Name, new CadDynamicParameterInfo[0], new CadDynamicActionInfo[0]);

            // The places of the entities as the edits count them: attribute definitions left out.
            var places = block
                .Where(e => !e.IsErased && !(e is DxfAttributeDefinition))
                .Select((e, i) => (e.Handle, i))
                .ToDictionary(p => p.Handle, p => p.i, StringComparer.OrdinalIgnoreCase);
            IReadOnlyList<int> Places(IEnumerable<string> handles) =>
                handles.Where(places.ContainsKey).Select(h => places[h]).OrderBy(i => i).ToList();

            List<int> construction = Places(CadConstructionGeometry.Of(block).Select(e => e.Handle)).ToList();

            HashSet<string> hidden = CadDynamicBlockMaker.HiddenIn(block);
            var measured = CadDynamicBlockMaker.MeasuredBy(block, places);

            return new DynamicBlockRow
            {
                Table = TableRowOf(block),
                Constraints = OrNone(
                    block.GeometricConstraints.Select(g => new Dictionary<string, object>
                    {
                        ["type"] = g.Type.ToString().ToLowerInvariant(),
                        ["on"] = g.On.Select(r => CadDynamicBlockMaker.Describe(r, places)).ToList(),
                    })
                ),
                ConstraintParameters = OrNone(
                    block.ConstraintParameters.Select(p =>
                        HeldRow(p, measured.TryGetValue(p.Name, out var on) ? on : null, !hidden.Contains(p.Name))
                    )
                ),
                UserParameters = OrNone(block.UserParameters.Select(p => UserRow(p, !hidden.Contains(p.Name)))),
                CyclingOrder = CadDynamicBlockInfo.CyclingOrderOf(block),
                Construction = construction.Count == 0 ? null : construction,
                Parameters = info
                    .Parameters.Select(p => new DynamicParameterRow
                    {
                        Kind = p.Kind,
                        Name = p.Name,
                        Labels = p.Labels,
                        BasePoint = p.BasePoint.HasValue ? PointOf(p.BasePoint.Value) : null,
                        EndPoint = p.EndPoint.HasValue ? PointOf(p.EndPoint.Value) : null,
                        ValueSets = p.ValueSets.Any(v => v != null)
                            ? p.ValueSets.Select((v, i) => RowOfSet(v, p.IsAngle(i))).ToList()
                            : null,
                        VisibilityStates =
                            p.VisibilityStates.Count == 0
                                ? null
                                : p
                                    .VisibilityStates.Select(s => new VisibilityStateRow
                                    {
                                        Name = s.Name,
                                        Entities = s.Entities.Count,
                                        Indexes = Places(s.Entities.Select(e => e.Handle)),
                                    })
                                    .ToList(),
                        LookupColumns = p.LookupRows.Count == 0 ? null : p.LookupColumns,
                        LookupRows =
                            p.LookupRows.Count == 0
                                ? null
                                : p
                                    .LookupRows.Select(r => new LookupRowRow
                                    {
                                        Label = r.Label,
                                        Cells = r.Cells.Select((c, i) => p.CellShown(i, c)).ToList(),
                                    })
                                    .ToList(),
                        LookedUpColumns = LookedUp(p),
                        ReverseLookup = p.LookupRows.Count == 0 || p.ReverseLookup ? (bool?)null : false,
                        Unmatched = p.LookupRows.Count == 0 || p.Unmatched == "Custom" ? null : p.Unmatched,
                        Grips = p.TakesGrips || p.Grips > 0 ? p.Grips : (int?)null,
                        Descriptions = p.Descriptions.All(string.IsNullOrEmpty) ? null : p.Descriptions,
                        ShowProperties = p.ShowProperties ? (bool?)null : false,
                        ChainActions = p.ChainActions ? true : (bool?)null,
                        LabelAt = p.LabelAt.HasValue ? PointOf(p.LabelAt.Value) : null,
                    })
                    .ToList(),
                Actions = info
                    .Actions.Select(a => new DynamicActionRow
                    {
                        Kind = a.Kind,
                        Name = a.Name,
                        Parameter = a.Parameter,
                        Entities = a.Handles == null || a.Handles.Count == 0 ? a.Entities : Places(a.Handles).Count,
                        Indexes = Places(a.Handles),
                        TurnOnly = a.TurnedOnly == null || a.TurnedOnly.Count == 0 ? null : Places(a.TurnedOnly),
                        Frame = FrameRow(a.Frame),
                        ParameterPoint = a.ParameterPoint,
                        Multiplier = a.Multiplier == 1.0 ? (double?)null : EntityDescriber.R(a.Multiplier),
                        AngleOffset = a.AngleOffset == 0.0 ? (double?)null : EntityDescriber.R(Degrees(a.AngleOffset)),
                    })
                    .ToList(),
            };
        }

        private static IReadOnlyList<IReadOnlyDictionary<string, object>> OrNone(
            IEnumerable<Dictionary<string, object>> rows
        )
        {
            List<Dictionary<string, object>> list = rows.ToList();
            return list.Count == 0 ? null : list;
        }

        private static Dictionary<string, object> HeldRow(
            DxfBlockConstraintParameter p,
            IReadOnlyList<IReadOnlyDictionary<string, object>> on,
            bool shown
        )
        {
            bool angle = p.Type == DxfConstraintParameterType.Angular;
            var row = new Dictionary<string, object>
            {
                ["type"] =
                    p.Type == DxfConstraintParameterType.Diametric ? "diameter" : p.Type.ToString().ToLowerInvariant(),
                ["name"] = p.Name,
                ["expression"] = p.Expression,
                ["value"] = EntityDescriber.R(angle ? Degrees(p.Distance) : p.Distance),
                ["basePoint"] = PointOf(p.BasePoint),
                ["endPoint"] = PointOf(p.EndPoint),
                ["offset"] = EntityDescriber.R(p.LabelOffset),
                ["grips"] = p.Grips,
            };

            if (!string.IsNullOrEmpty(p.Description))
            {
                row["description"] = p.Description;
            }

            if (on != null)
            {
                row["on"] = on;
            }

            if (p.ValueSet != null)
            {
                row["valueSet"] = RowOfSet(p.ValueSet, angle);
            }

            if (!shown)
            {
                row["showProperties"] = false;
            }

            return row;
        }

        private static Dictionary<string, object> UserRow(DxfBlockUserParameter p, bool shown)
        {
            var row = new Dictionary<string, object>
            {
                ["type"] = p.Type == DxfUserParameterType.Text ? "string" : p.Type.ToString().ToLowerInvariant(),
                ["name"] = p.Name,
                ["value"] = p.Value,
            };

            if (!string.IsNullOrEmpty(p.Expression))
            {
                row["expression"] = p.Expression;
            }

            if (!string.IsNullOrEmpty(p.Description))
            {
                row["description"] = p.Description;
            }

            if (!shown)
            {
                row["showProperties"] = false;
            }

            return row;
        }

        /// <summary>The block properties table as <c>define_dynamic_block</c> and <c>edit_dynamic_block</c> take it back; null for none.</summary>
        private static DynamicTableRow TableRowOf(DxfBlockTableRecord block)
        {
            // Decimal degrees; a number as the table shows it, which written back keeps the value the file has.
            CadBlockTableRequest table =
                block.BlockPropertiesTable == null ? null : CadBlockTableRequest.Of(block, block.Name, default, 0);

            if (table == null)
            {
                return null;
            }

            object Given(int column, string shown) =>
                shown.Length == 0 ? null
                : !table.Columns[column].IsText
                && double.TryParse(shown, NumberStyles.Float, CultureInfo.InvariantCulture, out double number)
                    ? number
                : (object)shown;

            var unmatched = new Dictionary<string, object>();

            for (int c = 0; c < table.Columns.Count; c++)
            {
                if (table.Columns[c].DefaultValue.Length > 0)
                {
                    unmatched[CadBlockTableRequest.KeyOf(table.Columns, c)] = Given(c, table.Columns[c].DefaultValue);
                }
            }

            return new DynamicTableRow
            {
                Name = table.Name,
                Location = PointOf(table.Location),
                MustMatch = table.MustMatch ? true : (bool?)null,
                Columns = table.Columns.Select(c => c.Name).ToList(),
                Rows = table.Rows.Select(row => row.Select((cell, c) => Given(c, cell)).ToArray()).ToList(),
                Unmatched = unmatched.Count == 0 ? null : unmatched,
            };
        }

        /// <summary>Those of a lookup table's columns that are lookup properties themselves; null where none is.</summary>
        private static IReadOnlyList<string> LookedUp(CadDynamicParameterInfo p)
        {
            List<string> found =
                p.LookupRows.Count == 0
                    ? new List<string>()
                    : p.LookupColumns.Where((c, i) => p.LookupConnections[i] == "lookupString").ToList();
            return found.Count == 0 ? null : found;
        }

        private static object FrameRow(IReadOnlyList<GeoPoint2> frame)
        {
            if (frame.Count == 0)
            {
                return null;
            }

            double[] At(GeoPoint2 p) => new[] { EntityDescriber.R(p.X), EntityDescriber.R(p.Y) };

            return frame.Count == 2 ? (object)At(frame[0]).Concat(At(frame[1])).ToArray() : frame.Select(At).ToArray();
        }

        private static double[] PointOf(GeoPoint3 point) =>
            new[] { EntityDescriber.R(point.X), EntityDescriber.R(point.Y) };

        private static double Degrees(double radians) => radians * 180.0 / Math.PI;
    }
}
