using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    // BTABLE of the Block Editor, the block properties table.
    internal static partial class CadCommands
    {
        /// <summary>
        /// BTABLE: "Specify parameter location or [Palette]:", "Enter number of grips [0/1] &lt;1&gt;:", then the Block
        /// Properties Table; with a table in the block already, the table alone.
        /// </summary>
        private static IEnumerable<CadPrompt> BlockPropertiesTable(CadCommandContext c)
        {
            CadBlockEditor editor = AuthoringEditor(c);

            if (editor == null)
            {
                yield break;
            }

            // Refused before anything is asked, not after every row is typed.
            if (CadDynamicBlockMaker.TooOld(c.Database) is string old)
            {
                c.Write(old);
                yield break;
            }

            DxfBlockTableRecord block = editor.Space.Block;
            var options = new ParameterOptions();
            GeoPoint3 location = block.Origin;
            bool isNew = !CadBlockTableRequest.HasTable(block);

            if (isNew)
            {
                GeoPoint2? at = null;

                foreach (
                    CadPrompt prompt in FirstPoint(
                        c,
                        block,
                        "BlockTable",
                        CadTexts.Get("cmd.block-table.specify-parameter-location"),
                        new[] { "Palette" },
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

                location = new GeoPoint3(at.Value.X, at.Value.Y, block.Origin.Z);

                while (true)
                {
                    yield return CadPrompt.ForKeyword(
                        CadTexts.Get("cmd.block-table.enter-number-of-grips"),
                        new[] { "0", "1" },
                        "1"
                    );

                    if (c.Input.IsNone || c.Input.Is("1"))
                    {
                        break;
                    }

                    if (!c.Input.Is("0"))
                    {
                        yield break;
                    }

                    // The library writes a block table with its grip and cannot take it away.
                    c.Write(CadTexts.Get("cmd.block-table.a-block-table-with-no-grip"));
                }
            }

            CadBlockTableRequest table = CadBlockTableRequest.Of(block, editor.Name, location, c.Database.Aunits);

            if (table == null)
            {
                c.Write(CadTexts.Get("cmd.block-table.the-block-table-of-this-block"));
                yield break;
            }

            table.MakeParameter = (name, type, value, show) =>
                NewUserParameter(c, editor.Name, name, type, value, show);

            if (c.Session.Request("BTABLE", c.Document, table))
            {
                if (table.Action != CadDialogAction.Ok)
                {
                    yield break;
                }
            }
            else
            {
                bool typed = false;

                foreach (CadPrompt prompt in TypedBlockTable(c, table, any => typed = any))
                {
                    yield return prompt;
                }

                if (!typed)
                {
                    yield break;
                }
            }

            ChangeBlock(c, editor.Name, "Block Properties Table", target => // not translated: the name of an edit, read by programs
            {
                table.Write(target);

                if (isNew && options.Palette == false)
                {
                    DxfBlockElement made = DxfBlockAuthoring
                        .Elements(target)
                        .First(e => e.Kind == DxfBlockElementKind.BlockTable);
                    DxfBlockAuthoring.SetShowProperties(made, false);
                }
            });
        }

        // New Parameter (fx) of the window: the user parameter made at once, a refusal in AutoCAD's words.
        private static DxfBlockUserParameter NewUserParameter(
            CadCommandContext c,
            string blockName,
            string name,
            DxfUserParameterType type,
            string value,
            bool showProperties
        )
        {
            // An edit refused takes all the command did back, so what can be refused is tried on a block of its own first.
            if (
                DxfBlockAuthoring
                    .Elements(c.Space.Block)
                    .Exists(e => string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase))
                || CadParameters
                    .Rows(c.Document)
                    .Any(r => string.Equals(r.Name, name, StringComparison.OrdinalIgnoreCase))
                || CadParameters.TakenByAttribute(c.Space.Block, name)
            )
            {
                throw new ArgumentException("Parameter with the new name already exists.");
            }

            try
            {
                TryUserParameter(c.Document, name, type, value);
            }
            catch (Exception e)
                when (e is ArgumentException || e is InvalidOperationException || e is NotSupportedException)
            {
                throw new ArgumentException(
                    (e as ArgumentException)?.ParamName == "name"
                        ? CadBlockAuthoring.Readable(e)
                        : CadBlockTableRequest.BadValue
                );
            }

            DxfBlockUserParameter made = null;

            CadEditResult result = ChangeBlock(c, blockName, "New Parameter", target => // not translated: the name of an edit, read by programs
            {
                made = target.AddUserParameter(name, type, value);

                if (!showProperties)
                {
                    DxfBlockElement element = DxfBlockAuthoring
                        .Elements(target)
                        .First(e => e.Handle == made.NodeHandle);
                    DxfBlockAuthoring.SetShowProperties(element, false);
                }
            });

            return result.Succeeded && made != null ? made : throw new ArgumentException(result.Message);
        }

        // The parameter in an empty block beside the values of the drawing's, which its expression may read.
        private static void TryUserParameter(CadDocument document, string name, DxfUserParameterType type, string value)
        {
            var block = new DxfBlockTableRecord { Name = "TRY" };
            new DxfDatabase("AC1032").BlockTable.Add(block);

            foreach (CadParameterRow row in CadParameters.Rows(document))
            {
                block.AddUserParameter(
                    row.Name,
                    row.Text == null ? DxfUserParameterType.Real : DxfUserParameterType.Text,
                    row.Text ?? CadBlockAuthoring.Plain(row.Value)
                );
            }

            block.AddUserParameter(name, type, value);
        }

        // With no window: the properties of a new table by name, then a line for each row, the values parted by semicolons.
        private static IEnumerable<CadPrompt> TypedBlockTable(
            CadCommandContext c,
            CadBlockTableRequest table,
            Action<bool> got
        )
        {
            while (table.Columns.Count == 0)
            {
                string all = string.Join("; ", table.Available.Select(a => a.Name));

                if (all.Length == 0)
                {
                    c.Write(CadTexts.Get("cmd.block-table.the-block-has-no-parameter-or"));
                    yield break;
                }

                yield return CadPrompt
                    .ForString(CadTexts.Format("cmd.block-table.enter-properties-separated-by-semicolons", all))
                    .AllowingSpaces();
                string typed = c.Input.IsNone || string.IsNullOrWhiteSpace(c.Input.Text) ? all : c.Input.Text;
                var wanted = new List<CadBlockTableColumn>();

                foreach (string name in typed.Split(';').Select(n => n.Trim()).Where(n => n.Length > 0))
                {
                    CadBlockTableColumn found = CadBlockTableRequest.Named(table.Available.Except(wanted), name);

                    if (found == null)
                    {
                        c.Write(CadTexts.Line("cmd.block-table.the-block-has-no-property-to", name));
                        wanted.Clear();
                        break;
                    }

                    wanted.Add(found);
                }

                wanted.ForEach(table.AddColumn);
            }

            var had = table.Rows.ToList();
            var rows = new List<List<string>>();
            string shape = string.Join("; ", table.Columns.Select(column => column.Name));

            while (true)
            {
                yield return CadPrompt
                    .ForString(CadTexts.Format("cmd.block-table.enter-row-or-press-enter-to", shape))
                    .AllowingSpaces();

                if (c.Input.IsNone || string.IsNullOrWhiteSpace(c.Input.Text))
                {
                    break;
                }

                List<string> cells = c.Input.Text.Split(';').Select(cell => cell.Trim()).ToList();

                if (cells.Count != table.Columns.Count)
                {
                    c.Write(
                        CadTexts.Line(
                            "cmd.block-table.a-row-is-values-separated-by",
                            table.Columns.Count.ToString(CultureInfo.InvariantCulture)
                        )
                    );
                    continue;
                }

                // The row is audited with those taken before it, in place of the rows the table had.
                table.Rows.Clear();
                rows.ForEach(table.Rows.Add);
                table.Rows.Add(cells);
                CadBlockTableFault fault = table.Audit().FirstOrDefault(f => f.Row == rows.Count);
                table.Rows.Clear();
                had.ForEach(table.Rows.Add);

                if (fault != null)
                {
                    c.Write(fault.Message);
                    continue;
                }

                rows.Add(cells);
            }

            if (rows.Count == 0)
            {
                if (table.IsNew)
                {
                    c.Write(CadTexts.Get("cmd.block-table.table-is-empty"));
                }

                yield break;
            }

            table.Rows.Clear();
            rows.ForEach(table.Rows.Add);
            CadBlockTableFault left = table.Audit().FirstOrDefault();

            if (left != null)
            {
                c.Write(left.Message);
                yield break;
            }

            got(true);
        }
    }
}
