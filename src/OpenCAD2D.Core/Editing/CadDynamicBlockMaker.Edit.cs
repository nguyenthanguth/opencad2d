using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Remote;

namespace OpenCAD2D
{
    /// <summary>
    /// Small changes to a block that stays as it is: a parameter or an action added, changed or removed, the visibility states
    /// and what they show. It is the <c>edit_dynamic_block</c> edit of <see cref="CadMake"/>. A parameter or action added is
    /// read, checked and written as <see cref="Make"/> does one of its spec; the rest are the library's edits the Block Editor
    /// makes (<see cref="DxfBlockAuthoring"/>, <see cref="DxfBlockVisibility"/>, <see cref="DxfDynamicBlockWriter.Erase"/>).
    /// </summary>
    internal static partial class CadDynamicBlockMaker
    {
        /// <summary>
        /// Makes the changes as one undo step, "BEDIT", all or none: they are made first in a copy of the drawing, so that a
        /// refusal (of the spec, or of the library: a flip that the order of two actions would tell) comes before the drawing is
        /// touched, then in the block. The INSERTs of the block keep the values of the properties that are still there.
        /// </summary>
        /// <param name="document">The drawing.</param>
        /// <param name="blockName">The block, plain or dynamic.</param>
        /// <param name="changesText">The changes, a JSON array of objects, each with its <c>op</c>.</param>
        /// <returns>The labels of the properties the INSERTs of the block show afterwards.</returns>
        internal static IReadOnlyList<string> Edit(CadDocument document, string blockName, string changesText)
        {
            List<JsonObject> changes = ReadChanges(changesText);
            DxfDatabase database = document.Database;
            DxfBlockTableRecord found = Eligible(document, blockName, true);
            string name = found.Name;
            bool dynamic = found.IsDynamicBlock;
            Apply(CadDrawingFile.StateOf(database).BlockTable[name], changes);
            CadEditResult result = document.ApplyEdit(
                Step,
                new[] { new CadEditRecord(CadEditRecordKind.TableChanged, null, "Redefine block", null, name) }, // not translated: the name of an edit, read by programs
                s =>
                {
                    DxfBlockTableRecord target = s.Database.BlockTable[name];
                    Apply(target, changes);
                    CadConstraints.RedrawDimensions(document, target);

                    if (dynamic && !target.IsDynamicBlock)
                    {
                        DxfDynamicBlockRepresentation.Release(target);
                    }
                    else
                    {
                        UpdateAnonymous(target);
                    }
                }
            );

            if (!result.Succeeded)
            {
                throw new InvalidOperationException(result.Message);
            }

            return PropertiesShown(document.Database.BlockTable[name]);
        }

        private static List<JsonObject> ReadChanges(string text)
        {
            const string What = "The changes are a JSON array of objects {op, ...}, at least one."; // not translated: read by the MCP server
            object root;

            try
            {
                root = RemoteJson.Parse(text ?? string.Empty);
            }
            catch (FormatException exception)
            {
                throw new ArgumentException(What + " " + exception.Message, exception);
            }

            if (!(root is JsonArray array) || array.Count == 0 || !array.All(item => item is JsonObject))
            {
                throw new ArgumentException(What);
            }

            return array.Cast<JsonObject>().ToList();
        }

        private static void Apply(DxfBlockTableRecord block, List<JsonObject> changes)
        {
            for (int i = 0; i < changes.Count; i++)
            {
                JsonObject change = changes[i];
                string op = change.GetString("op");
                string where = "Change " + (i + 1) + (op == null ? string.Empty : " (" + op + ")"); // not translated: what the MCP server and Remote read
                List<DxfEntity> entities = EntitiesOf(block);
                // The words of the readers name the change as "It", as the refusal that wraps them names it.
                Guarded(where, entities, () => Apply(block, change, Normal(op), "It", entities)); // not translated: what the MCP server and Remote read
            }

            // A flip left holding a parameter whose actions another action edits (the action between them taken out) would be
            // refused when the property is set: it is refused here, where the change that leaves it so is made.
            foreach (DxfBlockElement element in DxfBlockAuthoring.Elements(block))
            {
                if (element.IsParameter && element.ChainActions && element.Kind != DxfBlockElementKind.Flip)
                {
                    Guarded("The changes", EntitiesOf(block), () => // not translated: what the MCP server and Remote read
                        block.Chainable(element.Node, element.Labels.Count > 0 ? element.Labels[0] : element.Name)
                    );
                }
            }
        }

        private static void Apply(
            DxfBlockTableRecord block,
            JsonObject change,
            string op,
            string where,
            List<DxfEntity> entities
        )
        {
            if (ChangeVariable(block, change, op, where))
            {
                return;
            }

            switch (op)
            {
                case "add" when change.ContainsKey("table"):
                    CheckKeys(change, where, "op", "table");

                    if (CadBlockTableRequest.HasTable(block))
                    {
                        throw new ArgumentException(
                            "The block has a block table already: op change puts another in it."
                        );
                    }

                    WriteTable(block, ReadTable(change.Get("table"), where), where);
                    break;
                case "change" when change.ContainsKey("table"):
                    CheckKeys(change, where, "op", "table");

                    if (!CadBlockTableRequest.HasTable(block))
                    {
                        throw new ArgumentException("The block has no block table: op add makes one.");
                    }

                    WriteTable(block, ReadTable(change.Get("table"), where), where);
                    break;
                case "add":
                    Add(block, change, where, entities);
                    break;
                case "change":
                    Change(block, change, where, entities);
                    break;
                case "remove":
                    CheckKeys(change, where, "op", "name", "action");
                    DxfDynamicBlockWriter.Erase(block, Named(block, change, where).Node);
                    break;
                case "addstate":
                    AddState(block, change, where);
                    break;
                case "renamestate":
                    CheckKeys(change, where, "op", "state", "to");
                    DxfBlockVisibility.Rename(
                        block,
                        Line(change, "state", where, "the state to rename"), // not translated: what the MCP server and Remote read
                        Line(change, "to", where, "its new name") // not translated: what the MCP server and Remote read
                    );
                    break;
                case "deletestate":
                    CheckKeys(change, where, "op", "state");
                    DxfBlockVisibility.Delete(block, Line(change, "state", where, "the state to delete")); // not translated: what the MCP server and Remote read
                    break;
                case "movestate":
                    MoveState(block, change, where);
                    break;
                case "convert":
                case "revert":
                    SetConstruction(block, change, where, entities, op == "convert");
                    break;
                case "cycleorder":
                    CheckKeys(change, where, "op", "grips");

                    if (change.Get("grips") == null)
                    {
                        throw new ArgumentException(
                            "cycleOrder needs grips, the names of the grips in order; [] leaves none to cycle."
                        );
                    }

                    Cycle(block, GripNames(change, "grips", where));
                    break;
                case "show":
                case "hide":
                    CheckKeys(change, where, "op", "entities", "state");
                    List<int> chosen = Entities(change, "entities", where);
                    CheckEntities(chosen, where, entities.Count);
                    DxfBlockVisibility.SetVisible(
                        block,
                        chosen == null ? entities : chosen.Select(n => entities[n]).ToList(),
                        change.ContainsKey("state")
                            ? Line(change, "state", where, "the state they are shown or hidden in") // not translated: what the MCP server and Remote read
                            : null,
                        op == "show"
                    );
                    break;
                default:
                    throw new ArgumentException(
                        "op is add, change, remove, addState, renameState, deleteState, moveState, show, hide, convert, revert or cycleOrder."
                    );
            }
        }

        /// <summary>BCONSTRUCTION's Convert and Revert of some entities of the block.</summary>
        private static void SetConstruction(
            DxfBlockTableRecord block,
            JsonObject change,
            string where,
            List<DxfEntity> entities,
            bool convert
        )
        {
            CheckKeys(change, where, "op", "entities");
            List<int> chosen = Entities(change, "entities", where);
            CheckEntities(chosen, where, entities.Count);

            foreach (DxfEntity entity in chosen == null ? entities : chosen.Select(n => entities[n]))
            {
                // Revert leaves an ordinary object as it is, one a visibility state hides among them.
                if (CadConstructionGeometry.Is(entity) == convert)
                {
                    continue;
                }

                if (convert)
                {
                    CadConstructionGeometry.Convert(entity);
                }
                else
                {
                    CadConstructionGeometry.Revert(entity);
                }
            }

            if (!convert)
            {
                DxfBlockVisibility.KeepFirstState(block);
            }
        }

        private static void AddState(DxfBlockTableRecord block, JsonObject change, string where)
        {
            CheckKeys(change, where, "op", "state", "show", "from");
            string state = Line(change, "state", where, "the name of the new state"); // not translated: what the MCP server and Remote read
            string show = Normal(Text(change, "show", where) ?? "none");
            DxfBlockVisibility.NewState how =
                show == "none" ? DxfBlockVisibility.NewState.HideAll
                : show == "all" ? DxfBlockVisibility.NewState.ShowAll
                : show == "same" ? DxfBlockVisibility.NewState.Copy
                : throw new ArgumentException(
                    "show is none, all or same (what the state from, or the first one, shows)."
                );
            string from = Text(change, "from", where)
                ?? block.GetVisibilityStates().Select(s => s.Name).FirstOrDefault();
            DxfBlockVisibility.Add(block, state, how, from);
        }

        private static void MoveState(DxfBlockTableRecord block, JsonObject change, string where)
        {
            CheckKeys(change, where, "op", "state", "to");
            string state = Line(change, "state", where, "the state to move"); // not translated: what the MCP server and Remote read
            List<string> names = block.GetVisibilityStates().Select(s => s.Name).ToList();
            int at = names.FindIndex(n => string.Equals(n, state, StringComparison.OrdinalIgnoreCase));

            if (at < 0)
            {
                throw new InvalidOperationException(
                    CadTexts.Format("cmd.dynamic-block-maker.the-block-has-no-visibility-state", state)
                );
            }

            double to = Number(change, "to", where, "the place in the list, from 0"); // not translated: what the MCP server and Remote read
            DxfBlockVisibility.Move(block, state, (int)Math.Max(-names.Count, Math.Min(names.Count, to)) - at);
        }

        /// <summary>The element a change names: <c>name</c> a parameter's label, else the name of a parameter or an action; or <c>action</c>, the place of an action in the list <c>get_block</c> gives.</summary>
        private static DxfBlockElement Named(DxfBlockTableRecord block, JsonObject change, string where)
        {
            List<DxfBlockElement> elements = DxfBlockAuthoring.Elements(block);

            if (change.ContainsKey("action"))
            {
                List<DxfBlockElement> actions = elements.Where(e => !e.IsParameter).ToList();
                double at = Number(change, "action", where, "the place of the action in get_block's list, from 0"); // not translated: what the MCP server and Remote read
                return at >= 0 && at < actions.Count && at == Math.Floor(at)
                    ? actions[(int)at]
                    : throw new ArgumentException("The block has " + actions.Count + " actions, numbered from 0.");
            }

            string name = Line(change, "name", where, "the label or the name of a parameter or action"); // not translated: what the MCP server and Remote read

            bool Same(string other) => string.Equals(other, name, StringComparison.OrdinalIgnoreCase);

            return elements.FirstOrDefault(e => e.IsParameter && e.Labels.Any(Same))
                ?? elements.FirstOrDefault(e => Same(e.Name))
                // A block table goes by the name of its property too: Block Table1.
                ?? elements.FirstOrDefault(e =>
                    e.Kind == DxfBlockElementKind.BlockTable && Same(block.BlockPropertiesTable?.Name)
                )
                ?? throw new ArgumentException(
                    "The block has no parameter or action "
                        + name
                        + (
                            elements.Count == 0
                                ? ": it is not dynamic."
                                : ": it has "
                                    + string.Join(
                                        ", ",
                                        elements.Select(e => e.IsParameter && e.Labels.Count > 0 ? e.Labels[0] : e.Name)
                                    )
                                    + "."
                        )
                );
        }

        private static ParameterKind? KindOf(DxfBlockElementKind kind)
        {
            switch (kind)
            {
                case DxfBlockElementKind.Linear:
                    return ParameterKind.Linear;
                case DxfBlockElementKind.Polar:
                    return ParameterKind.Polar;
                case DxfBlockElementKind.XY:
                    return ParameterKind.Xy;
                case DxfBlockElementKind.Point:
                    return ParameterKind.Point;
                case DxfBlockElementKind.Rotation:
                    return ParameterKind.Rotation;
                case DxfBlockElementKind.Flip:
                    return ParameterKind.Flip;
                case DxfBlockElementKind.Alignment:
                    return ParameterKind.Alignment;
                case DxfBlockElementKind.BasePoint:
                    return ParameterKind.BasePoint;
                case DxfBlockElementKind.Visibility:
                    return ParameterKind.Visibility;
                case DxfBlockElementKind.Lookup:
                    return ParameterKind.Lookup;
                default:
                    return null;
            }
        }

        /// <summary>Adds one parameter or action, checked against the parameters the block has as a spec's are against each other.</summary>
        private static void Add(DxfBlockTableRecord block, JsonObject change, string where, List<DxfEntity> entities)
        {
            CheckKeys(change, where, "op", "parameter", "action", "constraint", "constraintParameter", "userParameter");
            var variables = new Spec();

            if (change.Members.Count(m => m.Key != "op") != 1)
            {
                throw new ArgumentException(
                    "An add takes one of parameter, action, constraint, constraintParameter and userParameter."
                );
            }

            if (change.Get("constraint") is JsonObject constraint)
            {
                variables.Constraints.Add(ReadGeometric(constraint, "Constraint"));
            }
            else if (change.Get("constraintParameter") is JsonObject held)
            {
                variables.Held.Add(ReadHeld(held, "Constraint parameter")); // not translated: what the MCP server and Remote read
            }
            else if (change.Get("userParameter") is JsonObject user)
            {
                variables.Users.Add(ReadUser(user, "User parameter")); // not translated: what the MCP server and Remote read
            }

            if (variables.Constraints.Count + variables.Held.Count + variables.Users.Count == 1)
            {
                WriteConstraints(block, variables, entities);
                return;
            }

            var parameter = change.Get("parameter") as JsonObject;
            var action = change.Get("action") as JsonObject;

            if ((parameter == null) == (action == null))
            {
                throw new ArgumentException(
                    "An add takes parameter or action, one of them, an object with the keys of define_dynamic_block."
                );
            }

            var added = new Spec();
            var made = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            var inputs = new Dictionary<string, DxfBlockLookupInput>(StringComparer.OrdinalIgnoreCase);
            Spec all = Existing(block, made, inputs);

            if (parameter != null)
            {
                added.Parameters.Add(ReadParameter(parameter, 1));
                all.Parameters.AddRange(added.Parameters);
            }
            else
            {
                added.Actions.Add(ReadAction(action, 1));
                all.Actions.AddRange(added.Actions);
            }

            Check(all, entities.Count);
            Write(block, added, entities, made, inputs);
        }

        /// <summary>The parameters the block has, as those of a spec, for the checks a spec is given; each also registered for the writer.</summary>
        private static Spec Existing(
            DxfBlockTableRecord block,
            Dictionary<string, object> made,
            Dictionary<string, DxfBlockLookupInput> inputs
        )
        {
            var all = new Spec();

            foreach (DxfBlockElement element in DxfBlockAuthoring.Elements(block))
            {
                if (!element.IsParameter || !(KindOf(element.Kind) is ParameterKind kind))
                {
                    continue;
                }

                all.Parameters.Add(
                    new ParameterSpec
                    {
                        Where = "the block's " + element.Name, // not translated: what the MCP server and Remote read
                        Kind = kind,
                        Label = element.Labels.Count > 0 ? element.Labels[0] : null,
                        SecondLabel = element.Labels.Count > 1 ? element.Labels[1] : null,
                        Inputs = new List<string>(),
                    }
                );
                Register(element, made, inputs);
            }

            return all;
        }

        /// <summary>A parameter of the block as the writer of actions and lookup tables takes one.</summary>
        private static void Register(
            DxfBlockElement element,
            Dictionary<string, object> made,
            Dictionary<string, DxfBlockLookupInput> inputs
        )
        {
            foreach (string label in element.Labels)
            {
                made[label] = element.Parameter;
            }

            string first = element.Labels.Count > 0 ? element.Labels[0] : string.Empty;

            switch (element.Parameter)
            {
                case DxfBlockLinearParameter linear:
                    inputs[first] = DxfBlockLookupInput.Distance(linear);
                    break;
                case DxfBlockPolarParameter polar:
                    inputs[first] = DxfBlockLookupInput.Distance(polar);
                    inputs[element.Labels[1]] = DxfBlockLookupInput.Angle(polar);
                    break;
                case DxfBlockXYParameter xy:
                    inputs[first] = DxfBlockLookupInput.X(xy);
                    inputs[element.Labels[1]] = DxfBlockLookupInput.Y(xy);
                    break;
                case DxfBlockPointParameter point:
                    inputs[first + " X"] = DxfBlockLookupInput.X(point);
                    inputs[first + " Y"] = DxfBlockLookupInput.Y(point);
                    break;
                case DxfBlockRotationParameter rotation:
                    inputs[first] = DxfBlockLookupInput.Angle(rotation);
                    break;
            }
        }

        private static void Change(DxfBlockTableRecord block, JsonObject change, string where, List<DxfEntity> entities)
        {
            DxfBlockElement element = Named(block, change, where);

            if (element.IsParameter)
            {
                ChangeParameter(block, element, change, where, entities);
            }
            else
            {
                ChangeAction(block, element, change, where, entities);
            }
        }

        private static void ChangeParameter(
            DxfBlockTableRecord block,
            DxfBlockElement element,
            JsonObject change,
            string where,
            List<DxfEntity> entities
        )
        {
            foreach (string key in new[] { "from", "to", "at", "radius", "angle", "states" })
            {
                if (change.ContainsKey(key))
                {
                    throw new NotSupportedException(
                        "The points and states (op addState and the rest) of a parameter are not changed in place: remove it and add it again, which gives its block references its value anew." // not translated: what the MCP server and Remote read
                    );
                }
            }

            // A parameter by its label: what is refused is read by whoever named it.
            where = element.Labels.Count > 0 ? element.Labels[0] : element.Name;
            var keys = new List<string> { "op", "name", "rename", "showProperties", "chainActions", "labelAt" };

            if (DxfDynamicBlockWriter.GripCounts(element.Kind).Length > 0)
            {
                keys.AddRange(new[] { "grips", "resetGrips" });
            }

            if (element.Kind == DxfBlockElementKind.Lookup)
            {
                keys.AddRange(new[] { "inputs", "rows", "reverseLookup", "unmatched" });
            }

            string second = element.Kind == DxfBlockElementKind.Polar ? "angle" : "y";

            if (element.Labels.Count > 0)
            {
                keys.AddRange(new[] { "label", "description", "valueSet" });
            }

            if (element.Labels.Count > 1)
            {
                keys.AddRange(new[] { second + "Label", second + "Description", second + "ValueSet" });
            }

            CheckKeys(change, where, keys.ToArray());
            var keysOf = new[]
            {
                new[] { "label", "description", "valueSet" },
                new[] { second + "Label", second + "Description", second + "ValueSet" },
            };

            for (int i = 0; i < element.Labels.Count && i < 2; i++)
            {
                if (change.ContainsKey(keysOf[i][0]))
                {
                    DxfBlockAuthoring.SetLabel(element, i, Line(change, keysOf[i][0], where, "the new label")); // not translated: what the MCP server and Remote read
                }

                if (change.ContainsKey(keysOf[i][1]))
                {
                    DxfBlockAuthoring.SetDescription(element, i, Text(change, keysOf[i][1], where));
                }

                if (change.ContainsKey(keysOf[i][2]))
                {
                    bool angle =
                        element.Kind == DxfBlockElementKind.Rotation
                        || (element.Kind == DxfBlockElementKind.Polar && i == 1);
                    DxfBlockParameterValueSet set =
                        change.Get(keysOf[i][2]) == null ? null : Set(change, keysOf[i][2], where).ToSet(angle);
                    HoldsOwn(element, i, angle, set);
                    DxfBlockAuthoring.SetValueSet(element, i, set);
                }
            }

            if (YesNo(change, "showProperties", where) is bool show)
            {
                DxfBlockAuthoring.SetShowProperties(element, show);
            }

            if (YesNo(change, "chainActions", where) is bool chain)
            {
                DxfBlockAuthoring.SetChainActions(element, chain);
            }

            Place(block, element, change, where);
            string handle = element.Handle;

            if (change.ContainsKey("grips"))
            {
                int count = ReadGrips(change, where, element.Kind);
                DxfDynamicBlockWriter.SetGripCount(CadBlockAuthoring.Find(block, handle), count);
            }

            if (YesNo(change, "resetGrips", where) == true)
            {
                DxfDynamicBlockWriter.ResetGrips(CadBlockAuthoring.Find(block, handle));
            }

            if (new[] { "inputs", "rows", "reverseLookup", "unmatched" }.Any(change.ContainsKey))
            {
                List<RowSpec> rows = change.ContainsKey("rows") ? ReadRows(change, where) : null;

                if (rows != null && rows.Count == 0)
                {
                    throw new ArgumentException(
                        where + ": rows replaces every row of the table, and needs one at least."
                    );
                }

                SetTable(
                    block,
                    CadBlockAuthoring.Find(block, handle),
                    change.ContainsKey("inputs") ? ReadInputs(change, where) : null,
                    rows,
                    YesNo(change, "reverseLookup", where),
                    Text(change, "unmatched", where),
                    where
                );
            }

            // Against every name a property has, a point parameter's two among them: the library's own check reads labels.
            if (change.ContainsKey("label") || change.ContainsKey(second + "Label"))
            {
                Check(
                    Existing(
                        block,
                        new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase),
                        new Dictionary<string, DxfBlockLookupInput>(StringComparer.OrdinalIgnoreCase)
                    ),
                    entities.Count
                );
            }
        }

        /// <summary>A lookup parameter with a table the spec cannot give the library's one call: BPARAMETER looKup, BACTION Lookup and BLOOKUPTABLE in turn.</summary>
        private static void AddTabled(DxfBlockTableRecord block, ParameterSpec p, GeoPoint3 location)
        {
            DxfDynamicBlockWriter.AddLookupAlone(block, p.Label, p.Description ?? string.Empty, location);
            DxfBlockElement parameter = DxfBlockAuthoring
                .Elements(block)
                .Last(e => e.Kind == DxfBlockElementKind.Lookup);
            SetTable(block, parameter, p.Inputs, p.Rows, p.ReverseLookup ?? true, p.Unmatched, p.Where);
        }

        /// <summary>
        /// Writes the Property Lookup Table of a lookup parameter as BLOOKUPTABLE's OK does, refused where its Audit finds a fault.
        /// What is null stays as it is. A parameter with no lookup action gets one.
        /// </summary>
        private static void SetTable(
            DxfBlockTableRecord block,
            DxfBlockElement parameter,
            List<string> inputs,
            List<RowSpec> rows,
            bool? reverse,
            string unmatched,
            string where
        )
        {
            string handle = parameter.Handle;
            int node = parameter.Node;

            DxfBlockElement ActionOf() =>
                DxfBlockAuthoring
                    .Elements(block)
                    .FirstOrDefault(e =>
                        e.Kind == DxfBlockElementKind.LookupAction
                        && DxfDynamicBlockWriter.LookupGridOf(e).Columns.Any(c => c.LookedUp && c.Node == node)
                    );

            DxfBlockElement action = ActionOf();

            if (action == null)
            {
                GeoPoint3 at = parameter.At ?? block.Origin;
                double step = CadBlockAuthoring.ExtentOf(block) * 0.1;
                DxfDynamicBlockWriter.AddLookupAction(
                    CadBlockAuthoring.Find(block, handle),
                    new GeoPoint3(at.X + step, at.Y - step, at.Z)
                );
                action = ActionOf();
            }

            // Read, changed and written as BLOOKUPTABLE does it: a cell shown is the cell the file holds, to the letter.
            CadLookupTableRequest table = CadLookupTableRequest.Of(block.Name, 0, action);
            CadLookupColumn own = table.ColumnList.First(c => c.IsLookup && c.Node == node);
            List<CadLookupColumn> given = table.ColumnList.FindAll(c => c != own);

            if (inputs != null)
            {
                if (rows == null)
                {
                    throw new ArgumentException(where + ": give rows with inputs, a value in each row for each input.");
                }

                // The table's other lookup properties stand among the inputs by name, their texts in the rows.
                List<CadLookupColumn> offered = given.Concat(table.AvailableList.Where(c => !c.IsLookup)).ToList();
                var named = new List<CadLookupColumn>();

                foreach (string name in inputs)
                {
                    CadLookupColumn column = offered.Find(c =>
                        string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase)
                    )
                        ?? throw new ArgumentException(
                            where
                                + " reads the property "
                                + name
                                + ", which no parameter of the block gives: "
                                + string.Join(", ", offered.Select(c => c.Name))
                                + "."
                        );

                    if (named.Contains(column))
                    {
                        throw new ArgumentException(where + " reads a property twice: each input is listed once.");
                    }

                    named.Add(column);
                }

                CadLookupColumn missing = given.Find(c => c.IsLookup && !named.Contains(c));

                if (missing != null)
                {
                    throw new ArgumentException(
                        where
                            + ": the table looks up "
                            + missing.Name
                            + " too: name it in inputs, with its text in each row."
                    );
                }

                List<CadLookupColumn> lookups = table.ColumnList.FindAll(c => c.IsLookup);
                table.ColumnList.Clear();
                table.ColumnList.AddRange(named.Where(c => !c.IsLookup));
                table.ColumnList.AddRange(lookups);
                given = named;
            }

            if (rows != null)
            {
                List<string> names = given.ConvertAll(c => c.Name);
                table.Rows.Clear();

                foreach (RowSpec row in rows)
                {
                    CheckCells(row, names, where);
                    table.Rows.Add(
                        table
                            .ColumnList.Select(c =>
                                c == own ? row.Label : CellText(c, row.Values[given.IndexOf(c)], where)
                            )
                            .ToList()
                    );
                }
            }

            own.ReverseLookup = reverse ?? own.ReverseLookup;

            if (unmatched != null)
            {
                own.Unmatched = unmatched;
            }

            string audit = table.Audit(out int at0, out int col);

            if (audit != "No errors found.")
            {
                throw new ArgumentException(
                    audit == "Invalid data for cell."
                        ? where
                            + ": row "
                            + (at0 + 1)
                            + ": "
                            + table.ColumnList[col].Name
                            + " does not take "
                            + table.Rows[at0][col]
                            + "."
                        : where + ": row " + (at0 + 1) + " of the table: " + audit
                );
            }

            DxfDynamicBlockWriter.SetLookupGrid(action, table.ToGrid());
        }

        /// <summary>
        /// A value of a row as the text of its cell in the table, which the table's Audit then reads: a list's values parted by
        /// commas, a flip by its state's words, a visibility state by its name either case. A cell the table had keeps the text
        /// it was shown with, 89 for 89.0 and Flipped for 1, so that what the file holds for it is written back.
        /// </summary>
        private static string CellText(CadLookupColumn column, object value, string where)
        {
            string Refused() => where + ": " + column.Name + " does not take " + RemoteJson.Write(value) + "."; // not translated: read by the MCP server

            if (column.IsText)
            {
                string text =
                    value as string
                    ?? throw new ArgumentException(
                        where + ": " + column.Name + " takes a text, as \"7\", not " + RemoteJson.Write(value) + "."
                    );
                return column.Choices?.FirstOrDefault(n =>
                    string.Equals(n, text.Trim(), StringComparison.OrdinalIgnoreCase)
                )
                    ?? text.Trim();
            }

            var shown = new List<string>();
            var exact = new List<string>();

            foreach (object item in ItemsOf(value))
            {
                foreach (object part in item is string text ? text.Split(',') : new[] { item })
                {
                    string word = (part as string)?.Trim();
                    double number = 0.0;

                    if (
                        word != null
                        && !double.TryParse(word, NumberStyles.Float, CultureInfo.InvariantCulture, out number)
                    )
                    {
                        // Left as it is for the Audit to tell, but for a flip's words in either case.
                        string state = column.Choices?.FirstOrDefault(n =>
                            string.Equals(n, word, StringComparison.OrdinalIgnoreCase)
                        );
                        shown.Add(state ?? word);
                        exact.Add(state ?? word);
                        continue;
                    }

                    if (word == null)
                    {
                        number = AsNumber(part, Refused());
                    }

                    if (column.IsFlip && (number == 0.0 || number == 1.0))
                    {
                        shown.Add(column.Choices[(int)number]);
                        exact.Add(column.Choices[(int)number]);
                    }
                    else
                    {
                        shown.Add(number.ToString("0.########", CultureInfo.InvariantCulture));
                        exact.Add(number.ToString("R", CultureInfo.InvariantCulture));
                    }
                }
            }

            string kept = string.Join(", ", shown);
            return column.Read.ContainsKey(kept) ? kept : string.Join(", ", exact);
        }

        /// <summary>Refuses a value set that leaves out the block's own value of a property, as the library refuses one given to a new parameter: the edit in place takes any.</summary>
        private static void HoldsOwn(DxfBlockElement element, int which, bool angle, DxfBlockParameterValueSet set)
        {
            if (set == null || !element.Base.HasValue || !element.End.HasValue)
            {
                return;
            }

            GeoVector3 along = element.Base.Value.GetVectorTo(element.End.Value);
            double own =
                angle ? Math.Atan2(along.Y, along.X)
                : element.Kind == DxfBlockElementKind.XY ? Math.Abs(which == 0 ? along.X : along.Y)
                : along.Length;
            double turn = 2.0 * Math.PI;
            bool held;

            if (angle)
            {
                own = (own % turn + turn) % turn;
                double slack = Tolerance.Default.EqualVector;
                held = set.Holds(own, slack) || set.Holds(own + turn, slack) || set.Holds(own - turn, slack);
            }
            else
            {
                held = set.Holds(own);
            }

            if (!held)
            {
                throw new ArgumentException(
                    "The value set leaves out the block's own value, "
                        + (angle ? own / RadiansPerDegree : own).ToString("0.###", CultureInfo.InvariantCulture)
                        + "."
                );
            }
        }

        /// <summary>The label's place and the element's name, where a change gives them.</summary>
        private static void Place(DxfBlockTableRecord block, DxfBlockElement element, JsonObject change, string where)
        {
            if (change.ContainsKey("labelAt"))
            {
                GeoPoint2 at = Point(change, "labelAt", where, "where it is shown"); // not translated: what the MCP server and Remote read
                DxfBlockAuthoring.SetLocation(element, new GeoPoint3(at.X, at.Y, block.Origin.Z));
            }

            if (change.ContainsKey("rename"))
            {
                DxfBlockAuthoring.Rename(element, Line(change, "rename", where, "the new name")); // not translated: what the MCP server and Remote read
            }
        }

        private static void ChangeAction(
            DxfBlockTableRecord block,
            DxfBlockElement action,
            JsonObject change,
            string where,
            List<DxfEntity> entities
        )
        {
            bool moves =
                action.Kind == DxfBlockElementKind.Move
                || action.Kind == DxfBlockElementKind.Stretch
                || action.Kind == DxfBlockElementKind.PolarStretch;
            var keys = new List<string> { "op", "name", "action", "rename", "labelAt" };

            if (action.Kind != DxfBlockElementKind.LookupAction && action.Kind != DxfBlockElementKind.OtherAction)
            {
                keys.Add("entities");
            }

            if (moves)
            {
                keys.AddRange(new[] { "multiplier", "angleOffset" });
            }

            if (action.Kind == DxfBlockElementKind.Move || action.Kind == DxfBlockElementKind.Stretch)
            {
                keys.Add("parameterPoint");
            }

            if (action.Kind == DxfBlockElementKind.Stretch || action.Kind == DxfBlockElementKind.PolarStretch)
            {
                keys.Add("frame");
            }

            if (action.Kind == DxfBlockElementKind.Array)
            {
                keys.AddRange(new[] { "spacing", "rowSpacing" });
            }

            CheckKeys(change, where, keys.ToArray());

            if (change.ContainsKey("entities") || change.ContainsKey("frame"))
            {
                action = Reselect(block, action, change, where, entities);
            }

            if (change.ContainsKey("multiplier"))
            {
                double multiplier = Number(change, "multiplier", where, "what the distance moved is multiplied by"); // not translated: what the MCP server and Remote read

                if (multiplier == 0.0)
                {
                    throw new ArgumentException("The multiplier is not nought.");
                }

                DxfBlockAuthoring.SetMultiplier(action, multiplier);
            }

            if (change.ContainsKey("angleOffset"))
            {
                DxfBlockAuthoring.SetAngleOffset(
                    action,
                    Number(change, "angleOffset", where, "degrees") * RadiansPerDegree
                );
            }

            if (change.ContainsKey("parameterPoint"))
            {
                string point = Normal(Line(change, "parameterPoint", where, "start, end, xCorner or yCorner")); // not translated: what the MCP server and Remote read

                if (point != "start" && point != "end" && point != "xcorner" && point != "ycorner")
                {
                    throw new ArgumentException("parameterPoint is start, end, xCorner or yCorner.");
                }

                DxfBlockAuthoring.SetFollowedPoint(
                    action,
                    point == "start" || point == "ycorner",
                    point == "start" || point == "xcorner"
                );
            }

            foreach (string key in new[] { "spacing", "rowSpacing" })
            {
                if (change.ContainsKey(key))
                {
                    double spacing = Number(change, key, where, "the distance from one copy to the next"); // not translated: what the MCP server and Remote read

                    if (spacing <= Tolerance.Default.EqualPoint)
                    {
                        throw new ArgumentException(
                            "The spacing of an array is a finite number above the point tolerance."
                        );
                    }

                    DxfBlockAuthoring.SetSpacing(action, key == "rowSpacing", spacing);
                }
            }

            Place(block, action, change, where);
        }

        /// <summary>
        /// Gives an action other objects or a stretch another frame in its record, as the Block Editor's Modify Selection Set
        /// does: all else it holds stays. The action is first written anew over those objects on a copy of the drawing, which
        /// gives the refusals a new action has and the points a stretch holds; the record is then patched from it.
        /// </summary>
        private static DxfBlockElement Reselect(
            DxfBlockTableRecord block,
            DxfBlockElement action,
            JsonObject change,
            string where,
            List<DxfEntity> entities
        )
        {
            var handles = new HashSet<string>(action.Entities, StringComparer.OrdinalIgnoreCase);
            List<string> now = entities.Where(e => handles.Contains(e.Handle)).Select(e => e.Handle).ToList();
            List<string> wanted = now;

            if (change.ContainsKey("entities"))
            {
                List<int> chosen = Entities(change, "entities", where);
                CheckEntities(chosen, where, entities.Count);
                wanted = (chosen == null ? entities : chosen.Select(n => entities[n]))
                    .Select(e => e.Handle)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }

            if (wanted.Count == 0)
            {
                throw new ArgumentException("An action is given one entity at least.");
            }

            bool frame = change.ContainsKey("frame") && !SameFrame(action, change);
            bool added = wanted.Except(now, StringComparer.OrdinalIgnoreCase).Any();
            bool removed = now.Except(wanted, StringComparer.OrdinalIgnoreCase).Any();

            if (!added && !removed && !frame)
            {
                return action;
            }

            // A flip that loses an entity may come to mirror a part of what another action works on: it is checked anew too.
            DxfItem written =
                added || frame || action.Kind == DxfBlockElementKind.FlipAction
                    ? WrittenAnew(block, action, change, where, wanted, frame)
                    : null;
            DxfDynamicBlockWriter.Reselect(block, action.Node, wanted, written, frame);
            return DxfBlockAuthoring.Elements(block).Find(e => e.Node == action.Node);
        }

        /// <summary>Whether the frame a change gives is the one the stretch has, corner for corner.</summary>
        private static bool SameFrame(DxfBlockElement action, JsonObject change)
        {
            var spec = new ActionSpec { Where = "The action" }; // not translated: what the MCP server and Remote read
            ReadFrame(change, spec);
            IReadOnlyList<GeoPoint2> has = CadDynamicBlockInfo.FrameOf(action);
            List<GeoPoint2> given = spec.Polygon?.ToList() ?? new List<GeoPoint2> { spec.Corner, spec.Opposite };

            // Two points are a rectangle's corners, given and kept in either order.
            List<GeoPoint2> Corners(IReadOnlyList<GeoPoint2> points) =>
                points.Count == 2
                    ? new List<GeoPoint2>
                    {
                        new GeoPoint2(Math.Min(points[0].X, points[1].X), Math.Min(points[0].Y, points[1].Y)),
                        new GeoPoint2(Math.Max(points[0].X, points[1].X), Math.Max(points[0].Y, points[1].Y)),
                    }
                    : points.ToList();

            List<GeoPoint2> a = Corners(has),
                b = Corners(given);
            return a.Count == b.Count && !a.Where((p, i) => !p.IsEqualTo(b[i], Tolerance.Default)).Any();
        }

        /// <summary>The record of the same action written anew over some entities on a copy of the drawing, which is thrown away.</summary>
        private static DxfItem WrittenAnew(
            DxfBlockTableRecord block,
            DxfBlockElement action,
            JsonObject change,
            string where,
            List<string> wanted,
            bool frame
        )
        {
            DxfBlockTableRecord copy = CadDrawingFile.StateOf(block.Item.File.Database).BlockTable[block.Name];
            List<DxfEntity> entities = EntitiesOf(copy);
            DxfBlockElement parameter = DxfBlockAuthoring
                .Elements(copy)
                .Find(e => e.IsParameter && e.Node == action.ParameterNode);

            if (parameter == null || KindOf(parameter.Kind) == null)
            {
                throw new NotSupportedException(
                    CadTexts.Get("cmd.dynamic-block-maker.the-action-follows-no-parameter-that")
                );
            }

            var taken = new HashSet<string>(wanted, StringComparer.OrdinalIgnoreCase);
            var spec = new ActionSpec
            {
                Kind =
                    action.Kind == DxfBlockElementKind.Move ? ActionKind.Move
                    : action.Kind == DxfBlockElementKind.Scale ? ActionKind.Scale
                    : action.Kind == DxfBlockElementKind.Stretch ? ActionKind.Stretch
                    : action.Kind == DxfBlockElementKind.PolarStretch ? ActionKind.PolarStretch
                    : action.Kind == DxfBlockElementKind.Array ? ActionKind.Array
                    : action.Kind == DxfBlockElementKind.Rotate ? ActionKind.Rotate
                    : ActionKind.Flip,
                Where = "The action with these entities", // not translated: what the MCP server and Remote read
                Parameter = parameter.Labels[0],
                Entities = Enumerable.Range(0, entities.Count).Where(i => taken.Contains(entities[i].Handle)).ToList(),
                Multiplier = action.Multiplier,
                AngleOffset = action.AngleOffset / RadiansPerDegree,
                Point =
                    action.FollowsBaseX ? (action.FollowsBaseY ? "start" : "yCorner")
                    : action.FollowsBaseY ? "xCorner"
                    : null,
                Spacing = action.ColumnSpacing,
                RowSpacing = action.RowSpacing,
            };

            if (frame)
            {
                ReadFrame(change, spec);
            }
            else
            {
                IReadOnlyList<GeoPoint2> has = CadDynamicBlockInfo.FrameOf(action);

                if (has.Count == 2)
                {
                    spec.Corner = has[0];
                    spec.Opposite = has[1];
                }
                else if (has.Count > 2)
                {
                    spec.Polygon = has.ToArray();
                }
            }

            DxfDynamicBlockWriter.Erase(copy, action.Node);
            var written = new Spec();
            written.Actions.Add(spec);
            var made = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            Register(
                DxfBlockAuthoring.Elements(copy).Find(e => e.Node == parameter.Node),
                made,
                new Dictionary<string, DxfBlockLookupInput>(StringComparer.OrdinalIgnoreCase)
            );
            Write(copy, written, entities, made);
            return DxfBlockAuthoring.Elements(copy).Last(e => !e.IsParameter).Item;
        }
    }
}
