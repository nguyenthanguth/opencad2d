using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    // BLOOKUPTABLE, BGRIPSET and BCYCLEORDER of the Block Editor, and the lookup parameter and action of BPARAMETER and BACTION.
    internal static partial class CadCommands
    {
        /// <summary>"Select ...:" a parameter or action of a kind wanted, asked again until one is picked or Enter.</summary>
        private static IEnumerable<CadPrompt> PickElement(
            CadCommandContext c,
            CadBlockEditor editor,
            string message,
            string refusal,
            Func<CadAuthoringElement, bool> wanted,
            Action<CadAuthoringElement> got
        )
        {
            while (true)
            {
                yield return CadPrompt.ForPoint(message);

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                CadAuthoringElement found = CadBlockAuthoring.ElementAt(
                    editor,
                    c.Input.Point,
                    c.Session.PickAperture * 2.0,
                    wanted
                );

                if (found != null)
                {
                    got(found);
                    yield break;
                }

                c.Write(refusal);
            }
        }

        private static CadEditResult ChangeBlock(
            CadCommandContext c,
            string blockName,
            string title,
            Action<DxfBlockTableRecord> change
        )
        {
            // A refusal is written to the command line by Apply.
            return c.Apply(new[] { new CadEditRecord(CadEditRecordKind.TableChanged, null, title, null, null) }, s =>
                change(s.Database.BlockTable[blockName])
            );
        }

        /// <summary>
        /// The lookup parameter of BPARAMETER: its place, then the number of grips; one with a grip has its values listed on a
        /// block reference once its lookup table looks back.
        /// </summary>
        private static IEnumerable<CadPrompt> LookupParameter(CadCommandContext c, CadBlockEditor editor)
        {
            DxfBlockTableRecord block = editor.Space.Block;
            var options = new ParameterOptions();
            GeoPoint2? at = null;

            foreach (
                CadPrompt prompt in FirstPoint(
                    c,
                    block,
                    "looKup",
                    CadTexts.Get("cmd.block-lookup.specify-parameter-location"),
                    new[] { "Name", "Label", "Description", "Palette" },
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

            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.block-lookup.enter-number-of-grips"),
                new[] { "0", "1" },
                "1"
            );

            if (!c.Input.IsNone && c.Input.Kind != CadInputKind.Keyword)
            {
                yield break;
            }

            bool grip = c.Input.IsNone || c.Input.Text == "1";
            var location = new GeoPoint3(at.Value.X, at.Value.Y, block.Origin.Z);

            ChangeBlock(c, editor.Name, "looKup parameter", target => // not translated: the name of an edit, read by programs
            {
                string label = options.Labels[0] ?? CadBlockAuthoring.FreeLabel(target, "Lookup"); // not translated: a label written into the drawing
                DxfDynamicBlockWriter.AddLookupAlone(target, label, options.Descriptions[0] ?? string.Empty, location);
                DxfBlockElement made = DxfBlockAuthoring
                    .Elements(target)
                    .Last(e => e.Kind == DxfBlockElementKind.Lookup);

                if (!grip)
                {
                    DxfDynamicBlockWriter.SetGripCount(made, 0);
                    made = CadBlockAuthoring.Find(target, made.Handle);
                }

                Finish(target, made.Handle, options, null);
            });
        }

        /// <summary>BACTION Lookup: the lookup parameter, then its new action's Property Lookup Table.</summary>
        private static IEnumerable<CadPrompt> LookupAction(CadCommandContext c, CadBlockEditor editor)
        {
            CadAuthoringElement parameter = null;

            foreach (
                CadPrompt prompt in PickElement(
                    c,
                    editor,
                    CadTexts.Get("cmd.block-lookup.select-parameter"),
                    InvalidParameter("Lookup"),
                    e => e.Kind == DxfBlockElementKind.Lookup,
                    e => parameter = e
                )
            )
            {
                yield return prompt;
            }

            if (parameter == null)
            {
                yield break;
            }

            string handle = parameter.Handle;
            double step = CadBlockAuthoring.ExtentOf(editor.Space.Block) * 0.1;
            GeoPoint3 at = parameter.Element.At ?? editor.Space.Block.Origin;

            if (DxfDynamicBlockWriter.LookupActionHeld(parameter.Element))
            {
                c.Write(CadTexts.Get("cmd.block-lookup.lookup-parameter-already-associated-with-a"));
                yield break;
            }

            // The parameter's action and the table filled in for it are one step.
            c.OpenUndoStep();
            CadEditResult added = ChangeBlock(c, editor.Name, "Lookup action", target => // not translated: the name of an edit, read by programs
                DxfDynamicBlockWriter.AddLookupAction(
                    CadBlockAuthoring.Find(target, handle),
                    new GeoPoint3(at.X + step, at.Y - step, at.Z)
                )
            );

            if (!added.Succeeded)
            {
                yield break;
            }

            DxfBlockElement action = DxfBlockAuthoring
                .Elements(editor.Space.Block)
                .Last(e => e.Kind == DxfBlockElementKind.LookupAction);

            foreach (CadPrompt prompt in LookupTable(c, editor, action))
            {
                yield return prompt;
            }
        }

        /// <summary>BLOOKUPTABLE: "Select lookup action:", then its Property Lookup Table.</summary>
        private static IEnumerable<CadPrompt> BlockLookupTable(CadCommandContext c)
        {
            CadBlockEditor editor = AuthoringEditor(c);

            if (editor == null)
            {
                yield break;
            }

            CadAuthoringElement picked = null;

            foreach (
                CadPrompt prompt in PickElement(
                    c,
                    editor,
                    CadTexts.Get("cmd.block-lookup.select-lookup-action"),
                    CadTexts.Get("cmd.block-lookup.object-selected-is-not-an-action"),
                    e => e.Kind == DxfBlockElementKind.LookupAction,
                    e => picked = e
                )
            )
            {
                yield return prompt;
            }

            if (picked == null)
            {
                yield break;
            }

            foreach (CadPrompt prompt in LookupTable(c, editor, picked.Element))
            {
                yield return prompt;
            }
        }

        /// <summary>
        /// The Property Lookup Table of an action: the window; with none, the input properties of a new table by name and then a
        /// line for each row, "values = label".
        /// </summary>
        private static IEnumerable<CadPrompt> LookupTable(
            CadCommandContext c,
            CadBlockEditor editor,
            DxfBlockElement action
        )
        {
            CadLookupTableRequest table;

            try
            {
                table = CadLookupTableRequest.Of(c.Document, action);
            }
            catch (ArgumentException exception)
            {
                c.Write(exception.Message);
                yield break;
            }

            if (c.Session.Request("BLOOKUPTABLE", c.Document, table))
            {
                if (table.Action != CadDialogAction.Ok)
                {
                    yield break;
                }
            }
            else
            {
                bool typed = false;

                foreach (CadPrompt prompt in TypedLookupTable(c, table, any => typed = any))
                {
                    yield return prompt;
                }

                if (!typed)
                {
                    yield break;
                }
            }

            string handle = table.ActionHandle;
            ChangeBlock(c, editor.Name, "Property Lookup Table", block => // not translated: the name of an edit, read by programs
                DxfDynamicBlockWriter.SetLookupGrid(CadBlockAuthoring.Find(block, handle), table.ToGrid())
            );
        }

        private static IEnumerable<CadPrompt> TypedLookupTable(
            CadCommandContext c,
            CadLookupTableRequest table,
            Action<bool> got
        )
        {
            while (!table.Columns.Any(column => !column.IsLookup))
            {
                string all = string.Join("; ", table.Available.Where(a => !a.IsLookup).Select(a => a.Name));

                if (all.Length == 0)
                {
                    c.Write(CadTexts.Get("cmd.block-lookup.the-block-has-no-parameter-whose"));
                    yield break;
                }

                yield return CadPrompt
                    .ForString(CadTexts.Format("cmd.block-lookup.enter-input-properties-separated-by-semicolons", all))
                    .AllowingSpaces();
                string typed = c.Input.IsNone || string.IsNullOrWhiteSpace(c.Input.Text) ? all : c.Input.Text;
                var wanted = new List<CadLookupColumn>();

                foreach (string name in typed.Split(';').Select(n => n.Trim()).Where(n => n.Length > 0))
                {
                    CadLookupColumn found = table.Available.FirstOrDefault(a =>
                        !a.IsLookup
                        && !wanted.Contains(a)
                        && string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase)
                    );

                    if (found == null)
                    {
                        c.Write(CadTexts.Line("cmd.block-lookup.the-block-has-no-property-to", name));
                        wanted.Clear();
                        break;
                    }

                    wanted.Add(found);
                }

                wanted.ForEach(table.AddColumn);
            }

            if (!table.Columns.Any(column => column.IsLookup))
            {
                CadLookupColumn lookup = table.Available.FirstOrDefault(a => a.IsLookup);

                if (lookup == null)
                {
                    c.Write(CadTexts.Get("cmd.block-lookup.the-table-has-no-lookup-property"));
                    yield break;
                }

                table.AddColumn(lookup);
            }

            var rows = new List<List<string>>();
            int inputs = table.Columns.Count(column => !column.IsLookup);
            string shape = string.Join("; ", table.Columns.Take(inputs).Select(column => column.Name));

            while (true)
            {
                yield return CadPrompt
                    .ForString(CadTexts.Format("cmd.block-lookup.enter-row-label-or-press-enter", shape))
                    .AllowingSpaces();

                if (c.Input.IsNone || string.IsNullOrWhiteSpace(c.Input.Text))
                {
                    break;
                }

                int equals = c.Input.Text.LastIndexOf('=');
                List<string> cells =
                    equals < 0
                        ? new List<string>()
                        : c.Input.Text.Substring(0, equals).Split(';').Select(cell => cell.Trim()).ToList();

                if (cells.Count != inputs)
                {
                    c.Write(
                        CadTexts.Line(
                            "cmd.block-lookup.a-row-is-values-separated-by",
                            inputs.ToString(CultureInfo.InvariantCulture)
                        )
                    );
                    continue;
                }

                while (cells.Count < table.Columns.Count)
                {
                    cells.Add(c.Input.Text.Substring(equals + 1).Trim());
                }

                // The row is audited with those taken before it, in place of the rows the table had.
                var had = table.Rows.ToList();
                table.Rows.Clear();
                rows.ForEach(table.Rows.Add);
                table.Rows.Add(cells);
                string audit = table.Audit(out int at, out _);
                table.Rows.Clear();
                had.ForEach(table.Rows.Add);

                if (at >= 0)
                {
                    c.Write(audit);
                    continue;
                }

                rows.Add(cells);
            }

            if (rows.Count > 0)
            {
                table.Rows.Clear();
                rows.ForEach(table.Rows.Add);
            }

            // A table just made is kept for its columns even with no row typed.
            got(true);
        }

        // ----- BGRIPSET -----

        /// <summary>BGRIPSET: the number of grips of a parameter, or its grips put back at its points.</summary>
        private static IEnumerable<CadPrompt> BlockGripSet(CadCommandContext c)
        {
            CadBlockEditor editor = AuthoringEditor(c);

            if (editor == null)
            {
                yield break;
            }

            CadAuthoringElement parameter = null;

            foreach (
                CadPrompt prompt in PickElement(
                    c,
                    editor,
                    CadTexts.Get("cmd.block-lookup.select-parameter-object"),
                    CadTexts.Get("cmd.block-lookup.object-selected-is-not-a-parameter"),
                    e => e.IsParameter && DxfDynamicBlockWriter.GripCounts(e.Kind).Length > 0,
                    e => parameter = e
                )
            )
            {
                yield return prompt;
            }

            if (parameter == null)
            {
                yield break;
            }

            string handle = parameter.Handle;
            string[] counts = DxfDynamicBlockWriter
                .GripCounts(parameter.Kind)
                .Select(n => n.ToString(CultureInfo.InvariantCulture))
                .ToArray();
            string now = DxfDynamicBlockWriter.GripsOf(parameter.Element).Count.ToString(CultureInfo.InvariantCulture);
            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.block-lookup.enter-number-of-grip-objects-for"),
                counts.Concat(new[] { "Reposition" }).ToArray(),
                now
            );

            if (c.Input.Kind != CadInputKind.Keyword)
            {
                yield break;
            }

            string chosen = c.Input.Text;
            ChangeBlock(c, editor.Name, "Grip set", block => // not translated: the name of an edit, read by programs
            {
                DxfBlockElement element = CadBlockAuthoring.Find(block, handle);

                if (chosen == "Reposition")
                {
                    DxfDynamicBlockWriter.ResetGrips(element);
                }
                else
                {
                    DxfDynamicBlockWriter.SetGripCount(element, int.Parse(chosen, CultureInfo.InvariantCulture));
                }
            });
        }

        // ----- BCYCLEORDER -----

        /// <summary>
        /// BCYCLEORDER: the Insertion Cycling Order dialog, the grips Ctrl goes through while INSERT drags the block; with no
        /// window, the names of the grips to cycle typed in the order wanted, separated by commas.
        /// </summary>
        private static IEnumerable<CadPrompt> BlockCycleOrder(CadCommandContext c)
        {
            CadBlockEditor editor = AuthoringEditor(c);

            if (editor == null)
            {
                yield break;
            }

            CadCycleOrderRequest request = CadCycleOrderRequest.Of(editor);

            if (request.Rows.Count == 0)
            {
                c.Write(CadTexts.Get("cmd.block-lookup.the-block-has-no-grips"));
                yield break;
            }

            if (c.Session.Request("BCYCLEORDER", c.Document, request))
            {
                if (request.Action != CadDialogAction.Ok)
                {
                    yield break;
                }
            }
            else
            {
                yield return CadPrompt
                    .ForString(
                        CadTexts.Format(
                            "cmd.block-lookup.enter-the-grips-to-cycle-through",
                            string.Join(", ", request.Rows.Where(r => r.Cycling).Select(r => r.Name))
                        )
                    )
                    .AllowingSpaces();

                if (c.Input.IsNone || string.IsNullOrWhiteSpace(c.Input.Text))
                {
                    yield break;
                }

                string unknown = request.Choose(c.Input.Text.Split(',').Select(n => n.Trim()).Where(n => n.Length > 0));

                if (unknown != null)
                {
                    c.Write(
                        CadTexts.Format(
                            "cmd.block-lookup.the-block-has-no-grip-grips",
                            unknown,
                            string.Join(", ", request.Rows.Select(r => r.Name))
                        )
                    );
                    yield break;
                }
            }

            ChangeBlock(c, editor.Name, "Insertion cycling order", request.Write); // not translated: the name of an edit, read by programs
        }
    }

    /// <summary>A grip of the Insertion Cycling Order dialog.</summary>
    public sealed class CadCycleOrderRow
    {
        internal CadCycleOrderRow(string element, int slot, string name, bool cycling)
        {
            Element = element;
            Slot = slot;
            Name = name;
            Cycling = cycling;
        }

        /// <summary>The grip's name: its parameter's label, with "start" or "end" where the parameter has more grips than one.</summary>
        public string Name { get; }

        /// <summary>Whether Ctrl goes through the grip while INSERT drags the block.</summary>
        public bool Cycling { get; set; }

        internal string Element { get; }

        internal int Slot { get; }
    }

    /// <summary>
    /// The Insertion Cycling Order dialog of BCYCLEORDER: the grips of the block open in their order, which a window changes
    /// before it sets <see cref="Action"/> to <see cref="CadDialogAction.Ok"/>.
    /// </summary>
    public sealed class CadCycleOrderRequest
    {
        internal CadCycleOrderRequest(string block)
        {
            Block = block;
        }

        /// <summary>The block open in the Block Editor.</summary>
        public string Block { get; }

        /// <summary>The grips, those cycled through first in their order; a window moves them.</summary>
        public IList<CadCycleOrderRow> Rows { get; } = new List<CadCycleOrderRow>();

        /// <summary>What the window chose.</summary>
        public CadDialogAction Action { get; set; }

        internal static CadCycleOrderRequest Of(CadBlockEditor editor) =>
            Of(editor.Name, editor.Elements.Select(e => e.Element));

        /// <summary>The grips of the elements of a block, as the dialog lists them.</summary>
        internal static CadCycleOrderRequest Of(string blockName, IEnumerable<DxfBlockElement> elements)
        {
            var found = new List<KeyValuePair<int, CadCycleOrderRow>>();

            foreach (DxfBlockElement element in elements.Where(e => e.IsParameter))
            {
                List<DxfBlockGripNode> grips = DxfDynamicBlockWriter.GripsOf(element);
                string label = element.Labels.Count > 0 ? element.Labels[0] : element.Name;

                foreach (DxfBlockGripNode grip in grips)
                {
                    string name =
                        grips.Count == 1 ? label
                        : grip.Slot == 0 ? label + " start" // not translated: a grip's name, as the drawing holds it
                        : grip.Slot == 1 ? label + " end" // not translated: a grip's name, as the drawing holds it
                        : label + " corner " + (grip.Slot - 1).ToString(CultureInfo.InvariantCulture); // not translated: a grip's name, as the drawing holds it
                    int place =
                        grip.Cycling && grip.CyclingOrder >= 0 ? grip.CyclingOrder
                        : grip.Cycling ? int.MaxValue - 1
                        : int.MaxValue;
                    found.Add(
                        new KeyValuePair<int, CadCycleOrderRow>(
                            place,
                            new CadCycleOrderRow(element.Handle, grip.Slot, name, grip.Cycling)
                        )
                    );
                }
            }

            var request = new CadCycleOrderRequest(blockName);

            // OrderBy keeps the order of the graph between grips of one place.
            foreach (KeyValuePair<int, CadCycleOrderRow> row in found.OrderBy(f => f.Key))
            {
                request.Rows.Add(row.Value);
            }

            return request;
        }

        /// <summary>
        /// Makes the grips of the names the ones cycled through, in that order, the others after them; a name that no grip has,
        /// or that is given twice, is returned and nothing is changed.
        /// </summary>
        internal string Choose(IEnumerable<string> names)
        {
            var order = new List<CadCycleOrderRow>();

            foreach (string name in names)
            {
                CadCycleOrderRow row = Rows.FirstOrDefault(r =>
                    !order.Contains(r) && string.Equals(r.Name, name, StringComparison.OrdinalIgnoreCase)
                );

                if (row == null)
                {
                    return name;
                }

                order.Add(row);
            }

            foreach (CadCycleOrderRow row in Rows)
            {
                row.Cycling = order.Contains(row);
            }

            order.AddRange(Rows.Where(r => !r.Cycling));
            Rows.Clear();
            order.ForEach(Rows.Add);
            return null;
        }

        internal void Write(DxfBlockTableRecord block)
        {
            int order = 0;

            foreach (CadCycleOrderRow row in Rows)
            {
                DxfBlockElement element = CadBlockAuthoring.Find(block, row.Element);
                DxfBlockGripNode grip = DxfDynamicBlockWriter.GripsOf(element).Find(g => g.Slot == row.Slot);
                DxfDynamicBlockWriter.SetCycling(grip, row.Cycling, row.Cycling ? order++ : -1);
            }
        }
    }
}
