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
    /// <summary>The tools of dynamic blocks in use: the properties of an INSERT of one, set to a value, and put back to the block's own.</summary>
    internal sealed partial class DrawingTools
    {
        /// <summary>The word an app announces when it takes the <c>set_dynamic_property</c> and <c>reset_block</c> edits.</summary>
        private const string DynamicBlocksFeature = "dynamicBlocks";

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
                DxfBlockReference insert = DynamicInserts(drawing, new[] { Handle(handle) })[0];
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
                    Handle = insert.Handle,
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
                string label = name?.Trim();

                if (string.IsNullOrEmpty(label))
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
                        new CadMakeArgs().Set("handles", list.ToArray()).Set("name", label).Set("value", value)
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

                return new ChangedResult { Changed = changed.Count, Handles = changed };
            });

        [McpServerTool(
            Name = "reset_block",
            ReadOnly = false,
            Destructive = false,
            Idempotent = true,
            OpenWorld = false
        )]
        [Description(
            "Puts every dynamic property of block references that place a dynamic block back to the block's own values, as RESETBLOCK does: each places its dynamic block again as it is defined (a Width set to 1100 goes back to 900, a visibility state to the block's first), keeping its position, scale, rotation and attributes. A handle the drawing has not, an object that is not an INSERT, an INSERT of a block that is not dynamic and a block reference on a locked layer are refused, and a refused call changes nothing. One undo step."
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
                return new ChangedResult { Changed = changed.Count, Handles = changed };
            });

        /// <summary>The block references of the handles, each an INSERT of a dynamic block; refused, in words, for a handle the drawing has not, an object of another kind and a block that is not dynamic.</summary>
        private static List<DxfBlockReference> DynamicInserts(IDrawingBackend drawing, IReadOnlyList<string> handles)
        {
            IReadOnlyList<EntityRef> found = Q(drawing).FindAll(handles);
            var inserts = new List<DxfBlockReference>();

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

                inserts.Add(insert);
            }

            return inserts;
        }

        /// <summary>Makes an edit of dynamic blocks in the drawing, or in the app, which an app of an older version cannot do.</summary>
        private static IReadOnlyList<string> MakeDynamic(IDrawingBackend drawing, string what, CadMakeArgs args)
        {
            IDrawingEditing editing = Editing(drawing);

            if (drawing is RemoteBackend && !editing.MakesInApp(DynamicBlocksFeature))
            {
                throw new InvalidOperationException(
                    "The app is of a version that does not change dynamic blocks: update OpenCAD2D, or work on the drawing as a file."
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

            if (info == null)
            {
                return null;
            }

            return new DynamicBlockRow
            {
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
                                    })
                                    .ToList(),
                        LookupColumns = p.LookupRows.Count == 0 ? null : p.LookupColumns,
                        LookupRows =
                            p.LookupRows.Count == 0
                                ? null
                                : p
                                    .LookupRows.Select(r => new LookupRowRow { Label = r.Label, Cells = r.Cells })
                                    .ToList(),
                    })
                    .ToList(),
                Actions = info
                    .Actions.Select(a => new DynamicActionRow
                    {
                        Kind = a.Kind,
                        Name = a.Name,
                        Parameter = a.Parameter,
                        Entities = a.Entities,
                    })
                    .ToList(),
            };
        }

        private static double[] PointOf(GeoPoint3 point) =>
            new[] { EntityDescriber.R(point.X), EntityDescriber.R(point.Y) };

        private static double Degrees(double radians) => radians * 180.0 / Math.PI;
    }
}
