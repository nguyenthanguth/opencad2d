using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// Dynamic blocks in use, as AutoCAD 2021 drives them: the custom grips of a dynamic INSERT, a grip dragged or clicked, a
    /// property of the Custom group of Properties typed or chosen, and RESETBLOCK. Each change is one undo step, and the block
    /// is worked out anew by the library (<see cref="DxfDynamicBlockReferenceProperty.Value"/>) into an anonymous block that keeps
    /// its tie to the dynamic block, so that Properties still names it by the dynamic block's name. Parameters and actions are
    /// read, not added: the app drives the dynamic data a drawing holds.
    /// </summary>
    public static class CadDynamicBlocks
    {
        /// <summary>
        /// Gets the rows of the Custom group of Properties of a dynamic INSERT, as AutoCAD's palette lists them: each property
        /// it shows (<see cref="DxfDynamicBlockReferenceProperty.Show"/>) of a parameter the visibility state shown holds
        /// (<see cref="DxfDynamicBlockReferenceProperty.VisibleInCurrentVisibilityState"/>), by its name; a visibility state,
        /// a lookup's label and a flip's state (by the names its parameter gives them, Not flipped and Flipped) a drop-down of
        /// the values allowed; a distance to 4 places, an angle in degrees, a text and a table's row typed. A property AutoCAD
        /// keeps read only is read only.
        /// </summary>
        /// <param name="insert">The INSERT.</param>
        /// <param name="angle">How an angle in radians is written, as the rest of the palette writes one.</param>
        /// <returns>The rows; none where the INSERT places no dynamic block or its properties cannot be read.</returns>
        internal static List<CadPropertyRow> CustomRows(DxfBlockReference insert, Func<double, string> angle)
        {
            var rows = new List<CadPropertyRow>();

            foreach (
                KeyValuePair<CadPropertyRow, DxfDynamicBlockReferenceProperty> entry in CustomProperties(insert, angle)
            )
            {
                rows.Add(entry.Key);
            }

            return rows;
        }

        /// <summary>
        /// The rows <see cref="CustomRows"/> gives, each with the property of the INSERT it is the row of, read once: for a caller
        /// that wants the typed value and the units beside the text.
        /// </summary>
        internal static List<KeyValuePair<CadPropertyRow, DxfDynamicBlockReferenceProperty>> CustomProperties(
            DxfBlockReference insert,
            Func<double, string> angle
        )
        {
            var rows = new List<KeyValuePair<CadPropertyRow, DxfDynamicBlockReferenceProperty>>();

            foreach (DxfDynamicBlockReferenceProperty property in PropertiesOf(insert))
            {
                if (
                    string.IsNullOrEmpty(property.PropertyName)
                    || !property.Show
                    || !property.VisibleInCurrentVisibilityState
                    || rows.Exists(r => r.Key.Label == property.PropertyName)
                )
                {
                    continue;
                }

                rows.Add(
                    new KeyValuePair<CadPropertyRow, DxfDynamicBlockReferenceProperty>(
                        new CadPropertyRow(
                            property.PropertyName,
                            TextOf(property, angle),
                            property.ReadOnly,
                            ChoicesOf(property)
                        ),
                        property
                    )
                );
            }

            return rows;
        }

        /// <summary>
        /// Sets a property of the Custom group of the dynamic INSERTs among entities, as AutoCAD's palette sets it: a distance
        /// typed as a number, an angle in degrees, a flip's state by its name or as 0 or 1, a visibility state or a lookup's
        /// label by its name, a table's row by its index, a text as typed. The value is taken to the parameter's value set by
        /// the library, as AutoCAD takes it: a Width of a list of 800, 900 and 1 000 typed 870 is 900. One undo step.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="handles">The handles of the entities selected; those that are not INSERTs of a dynamic block with the
        /// property are passed over.</param>
        /// <param name="name">The name of the property, as the row's label: Width.</param>
        /// <param name="text">The text typed or chosen.</param>
        /// <returns>What came of it: refused, nothing written, where no INSERT has the property, an INSERT is on a locked layer
        /// or the text is not a value of the property; failed, the drawing as it was, where the library does not work the block
        /// out (its message said).</returns>
        /// <exception cref="ArgumentNullException">Thrown when the document, the handles, the name or the text is null.</exception>
        public static CadEditResult SetProperty(
            CadDocument document,
            IReadOnlyCollection<string> handles,
            string name,
            string text
        )
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            if (handles == null)
            {
                throw new ArgumentNullException(nameof(handles));
            }

            if (name == null)
            {
                throw new ArgumentNullException(nameof(name));
            }

            if (text == null)
            {
                throw new ArgumentNullException(nameof(text));
            }

            var planned = new List<CadEditRecord>();
            var values = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            var sorted = new List<string>(handles);
            sorted.Sort(StringComparer.OrdinalIgnoreCase);

            foreach (string handle in sorted)
            {
                if (
                    !(document.FindEntity(handle) is DxfBlockReference insert)
                    || !(FindVisible(insert, name) is DxfDynamicBlockReferenceProperty property)
                    || values.ContainsKey(handle)
                )
                {
                    continue;
                }

                if (property.ReadOnly)
                {
                    return CadEditResult.Refuse(ReadOnlyWords(insert, property.PropertyName));
                }

                if (CadLayerEditor.IsLocked(document.Database, insert.Layer))
                {
                    return CadEditResult.Refuse(
                        CadTexts.Format("error.dynamic-blocks.the-block-reference-is-on-a", handle)
                    );
                }

                string error = Parse(property, text.Trim(), out object value);

                if (error != null)
                {
                    return CadEditResult.Refuse(error);
                }

                if (value is short whole && NotAChoice(insert, property, whole) is string refusal)
                {
                    return CadEditResult.Refuse(refusal);
                }

                values.Add(handle, value);
                planned.Add(
                    new CadEditRecord(
                        CadEditRecordKind.Reshaped,
                        handle,
                        property.PropertyName,
                        TextOf(property, Degrees),
                        text.Trim()
                    )
                );
            }

            if (planned.Count == 0)
            {
                return CadEditResult.Refuse(
                    CadTexts.Format("error.dynamic-blocks.no-dynamic-block-selected-has-the", name)
                );
            }

            CadEditResult result = document.ApplyEdit("Properties", planned, s =>
            {
                foreach (CadEditRecord record in planned)
                {
                    Set(
                        (DxfBlockReference)s.Document.FindEntity(record.Handle),
                        record.Property,
                        values[record.Handle],
                        true
                    );
                }
            });

            if (!result.Succeeded)
            {
                return result;
            }

            List<string> lacking = NotInTheCopies(document, planned);
            return lacking.Count == 0
                ? result
                : CadEditResult.Done(result.Records, result.Notices.Concat(lacking).ToList());
        }

        /// <summary>
        /// Why a read only property is not typed: for a column of a table to match, which AutoCAD 2021's Properties shows read
        /// only where it holds a value twice, the row of the table is what is set.
        /// </summary>
        private static string ReadOnlyWords(DxfBlockReference insert, string name) =>
            HeldByTable(insert, name)
                ? CadTexts.Format(
                    "cmd.dynamic-blocks.the-property-is-read-only-as",
                    name,
                    insert.DynamicBlockTableRecord.BlockPropertiesTable.Name
                )
                : CadTexts.Format("cmd.dynamic-blocks.the-property-is-read-only", name);

        // A state other than the two of a flip, or a row the block properties table has not: said in words of the app, not
        // in those of the exception the library would throw.
        private static string NotAChoice(
            DxfBlockReference insert,
            DxfDynamicBlockReferenceProperty property,
            short chosen
        )
        {
            if (property.StateNames.Count == 2)
            {
                return chosen == 0 || chosen == 1
                    ? null
                    : CadTexts.Format(
                        "cmd.dynamic-blocks.the-value-of-must-be-or",
                        property.PropertyName,
                        property.StateNames[0],
                        property.StateNames[1]
                    );
            }

            DxfBlockPropertiesTable table = insert.DynamicBlockTableRecord?.BlockPropertiesTable;
            return table == null || table.Name != property.PropertyName || chosen >= 0 && chosen < table.Rows.Count
                ? null
                : CadTexts.Format(
                    "cmd.dynamic-blocks.the-value-of-must-be-a",
                    property.PropertyName,
                    (table.Rows.Count - 1).ToString(CultureInfo.InvariantCulture)
                );
        }

        /// <summary>Whether a property is a column of a block properties table to match, which its rows set; an attribute of its name is none.</summary>
        internal static bool HeldByTable(DxfBlockReference insert, string name)
        {
            DxfBlockPropertiesTable table = insert.DynamicBlockTableRecord.BlockPropertiesTable;
            return table != null
                && table.MustMatch
                && table.Columns.Any(c => c.Name == name && c.Kind != DxfBlockPropertiesTableColumnKind.Attribute);
        }

        // A block the reference places of its own, made of the dynamic block's entities, has none of those the DWG holds that are
        // not read: each dynamic block it is so of is said, once.
        private static List<string> NotInTheCopies(CadDocument document, IEnumerable<CadEditRecord> records)
        {
            var said = new List<string>();

            foreach (CadEditRecord record in records)
            {
                if (
                    !(document.FindEntity(record.Handle) is DxfBlockReference insert)
                    || !IsDynamic(insert)
                    || !(insert.DynamicBlockTableRecord is DxfBlockTableRecord dynamic)
                    || !(insert.BlockTableRecord is DxfBlockTableRecord own)
                    || own.Name == dynamic.Name
                )
                {
                    continue;
                }

                int count = document.Database.UnreadEntityCount(dynamic);

                if (count == 0 || document.Database.UnreadEntityCount(own) > 0)
                {
                    continue;
                }

                string sentence = CadTexts.Plural(
                    "cmd.dynamic-blocks.objects-of-the-block-not-being",
                    count,
                    count.ToString(CultureInfo.InvariantCulture),
                    dynamic.Name
                );

                if (!said.Contains(sentence))
                {
                    said.Add(sentence);
                }
            }

            return said;
        }

        /// <summary>
        /// Puts every dynamic property of the dynamic INSERTs among entities back to the block's own, as AutoCAD's RESETBLOCK, an
        /// INSERT scaled unlike along its axes among them:
        /// each INSERT places its dynamic block again (<see cref="DxfBlockReference.ResetBlock"/>), keeping its place and scale and
        /// the words of its attributes; an attribute whose definition has Lock position goes back to its place in the block, one
        /// that a Width of 35 took to (35, 3) to (30, 3) again. One undo step.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="handles">The handles of the entities; those that are not INSERTs of a dynamic block are passed over.</param>
        /// <returns>What came of it: done with a record of each INSERT reset, none where none was; refused for an INSERT on a
        /// locked layer.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the document or the handles are null.</exception>
        public static CadEditResult ResetBlock(CadDocument document, IReadOnlyCollection<string> handles)
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            if (handles == null)
            {
                throw new ArgumentNullException(nameof(handles));
            }

            var planned = new List<CadEditRecord>();
            var sorted = new List<string>(handles);
            sorted.Sort(StringComparer.OrdinalIgnoreCase);

            foreach (string handle in sorted)
            {
                if (
                    !(document.FindEntity(handle) is DxfBlockReference insert)
                    || !IsOfDynamicBlock(insert)
                    || planned.Exists(r => string.Equals(r.Handle, handle, StringComparison.OrdinalIgnoreCase))
                )
                {
                    continue;
                }

                if (CadLayerEditor.IsLocked(document.Database, insert.Layer))
                {
                    return CadEditResult.Refuse(
                        CadTexts.Format("error.dynamic-blocks.the-block-reference-is-on-a", handle)
                    );
                }

                planned.Add(
                    new CadEditRecord(
                        CadEditRecordKind.Reshaped,
                        handle,
                        "Reset block", // not translated: the name of an edit, read by programs
                        insert.Name,
                        insert.DynamicBlockTableRecord.Name
                    )
                );
            }

            if (planned.Count == 0)
            {
                return CadEditResult.Done(Array.Empty<CadEditRecord>());
            }

            return document.ApplyEdit("RESETBLOCK", planned, s =>
            {
                foreach (CadEditRecord record in planned)
                {
                    ((DxfBlockReference)s.Document.FindEntity(record.Handle)).ResetBlock();
                }
            });
        }

        /// <summary>
        /// Reads what the definition of a dynamic block holds, as the Block Editor lists it: each parameter (its kind, name, the
        /// labels of its properties, base and end points, value sets, visibility states and lookup rows) and each action (its
        /// kind, name, the parameter it follows and how many entities it works on), in the order the block keeps them. The
        /// drawing is not changed.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="blockName">The name of the block, either case: DOOR, not the anonymous <c>*U3</c> an INSERT of it
        /// places.</param>
        /// <returns>The definition; null where the drawing has no block of that name or the block holds no parameter or action
        /// (a plain block), or its evaluation graph is written in a way the library does not read.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the document or the name is null.</exception>
        public static CadDynamicBlockInfo Describe(CadDocument document, string blockName)
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            if (blockName == null)
            {
                throw new ArgumentNullException(nameof(blockName));
            }

            return document.Database.BlockTable.Has(blockName)
                ? Describe(document.Database.BlockTable[blockName])
                : null;
        }

        /// <summary>Reads a block's parameters and actions as <see cref="Describe(CadDocument, string)"/> does; null for a block with none or one the library cannot read.</summary>
        internal static CadDynamicBlockInfo Describe(DxfBlockTableRecord block)
        {
            try
            {
                return CadDynamicBlockInfo.Read(block);
            }
            catch (Exception exception)
                when (exception is NotSupportedException
                    || exception is InvalidOperationException
                    || exception is FormatException
                )
            {
                GeometryHelperLog.Warn(
                    "CadDynamicBlocks: the parameters and actions of " + block.Name + " could not be read.",
                    exception
                );
                return null;
            }
        }

        /// <summary>
        /// Clicks a custom grip of a dynamic INSERT, as AutoCAD does: a flip grip flips the block (its state 0 to 1, 1 to 0), one
        /// undo step. A grip of another kind is refused: a visibility, a lookup or a block table grip lists its values
        /// (<see cref="ValuesOf(CadDocument, string, int, out string)"/>), the others are dragged.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="handle">The handle of the INSERT.</param>
        /// <param name="gripIndex">The index of the grip, as <see cref="CadGrips.Of"/> gives it.</param>
        /// <returns>What came of it.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the document is null.</exception>
        public static CadEditResult Click(CadDocument document, string handle, int gripIndex)
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            if (!(GripOf(document, handle, gripIndex, out string refused) is CadGrip grip))
            {
                return CadEditResult.Refuse(refused);
            }

            if (grip.Kind != CadGripKind.CustomFlip)
            {
                return CadEditResult.Refuse(CadTexts.Get("error.dynamic-blocks.the-grip-is-not-a-flip"));
            }

            var insert = (DxfBlockReference)document.FindEntity(handle);
            string name = grip.Custom.PropertyNames[0];
            object now = Find(insert, name)?.Value;
            short flipped = now is short state && state == 1 ? (short)0 : (short)1;
            return Apply(
                document,
                handle,
                "Grip " + gripIndex, // not translated: the name of an edit, read by programs
                Convert.ToString(now, CultureInfo.InvariantCulture),
                flipped.ToString(CultureInfo.InvariantCulture),
                i => Set(i, name, flipped)
            );
        }

        /// <summary>
        /// Gets what a visibility, a lookup or a block table grip lists when clicked, as AutoCAD's list at the grip: the values
        /// allowed, in the parameter's order, and the one the INSERT shows, ticked; of a block table its rows, each its cells
        /// parted by commas, a distance in the drawing's units (LUNITS and LUPREC), as "100.0000, 50.0000", the row the INSERT
        /// shows ticked, none where it shows none.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="handle">The handle of the INSERT.</param>
        /// <param name="gripIndex">The index of the grip, as <see cref="CadGrips.Of"/> gives it.</param>
        /// <param name="current">The value the INSERT shows; null where the grip lists nothing.</param>
        /// <returns>The values; empty for a grip of another kind, or one of no INSERT.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the document is null.</exception>
        public static IReadOnlyList<string> ValuesOf(
            CadDocument document,
            string handle,
            int gripIndex,
            out string current
        )
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            return ValuesOf(document, handle, gripIndex, out current, out _);
        }

        /// <summary>
        /// The list of a grip as <see cref="ValuesOf(CadDocument, string, int, out string)"/> gives it, with the place in it of
        /// the value shown, -1 for none: two rows of a table may read alike.
        /// </summary>
        internal static IReadOnlyList<string> ValuesOf(
            CadDocument document,
            string handle,
            int gripIndex,
            out string current,
            out int place
        )
        {
            current = null;
            place = -1;

            if (
                !(GripOf(document, handle, gripIndex, out _) is CadGrip grip)
                || grip.Kind != CadGripKind.CustomList
                || !(
                    Find((DxfBlockReference)document.FindEntity(handle), grip.Custom.PropertyNames[0])
                    is DxfDynamicBlockReferenceProperty property
                )
            )
            {
                return Array.Empty<string>();
            }

            if (grip.Custom.GripType == DxfDynamicBlockGripType.BlockTable)
            {
                var insert = (DxfBlockReference)document.FindEntity(handle);
                IReadOnlyList<string> rows = RowsOf(document.Database, insert);

                if (property.Value is short row && row >= 0 && row < rows.Count)
                {
                    current = rows[row];
                    place = row;
                }

                return rows;
            }

            current = property.Value as string;
            var values = new List<string>();

            foreach (object allowed in property.GetAllowedValues())
            {
                if (allowed is string text && !values.Contains(text))
                {
                    values.Add(text);
                }
            }

            place = values.IndexOf(current);
            return values;
        }

        /// <summary>
        /// Chooses a value of the list of a visibility, a lookup or a block table grip, as AutoCAD's list at the grip: the state
        /// shown, the lookup's row, every value it looks up set with it, or the table's row, Block Table1 set to its index and
        /// every column with it. One undo step.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="handle">The handle of the INSERT.</param>
        /// <param name="gripIndex">The index of the grip, as <see cref="CadGrips.Of"/> gives it.</param>
        /// <param name="value">The value chosen, one of <see cref="ValuesOf(CadDocument, string, int, out string)"/>.</param>
        /// <returns>What came of it: refused for a grip of another kind or a value not listed.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the document or the value is null.</exception>
        public static CadEditResult Choose(CadDocument document, string handle, int gripIndex, string value)
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            if (value == null)
            {
                throw new ArgumentNullException(nameof(value));
            }

            IReadOnlyList<string> values = ValuesOf(document, handle, gripIndex, out _);
            int place = ((IList<string>)values).IndexOf(value);

            return place < 0
                ? CadEditResult.Refuse(CadTexts.Format("error.dynamic-blocks.the-grip-lists-no-value", value))
                : ChooseAt(document, handle, gripIndex, place);
        }

        /// <summary>
        /// Chooses the value at a place of the list of a grip, as <see cref="Choose"/> does a value: of a block table the row
        /// there, though an earlier one reads alike (200.00001 and 200.00002 both read 200.0000).
        /// </summary>
        internal static CadEditResult ChooseAt(CadDocument document, string handle, int gripIndex, int place)
        {
            IReadOnlyList<string> values = ValuesOf(document, handle, gripIndex, out string current);

            if (place < 0 || place >= values.Count)
            {
                return CadEditResult.Refuse(CadTexts.Format("error.dynamic-blocks.the-grip-lists-no-value-at", place));
            }

            DxfDynamicBlockGrip custom = CadGrips.Of(document.FindEntity(handle))[gripIndex].Custom;
            string name = custom.PropertyNames[0];
            object set = custom.GripType == DxfDynamicBlockGripType.BlockTable ? (short)place : (object)values[place];
            return Apply(document, handle, "Grip " + gripIndex, current, values[place], i => Set(i, name, set)); // not translated: the name of an edit, read by programs
        }

        /// <summary>
        /// The rows of the block properties table of an INSERT's dynamic block as the list at its grip names them: the cells of
        /// each, a distance in the drawing's units (LUNITS and LUPREC), an angle in its angle units (AUNITS and AUPREC), parted
        /// by commas. A table of Width and Height of the rows 100 by 50 and 200 by 80 lists "100.0000, 50.0000" and
        /// "200.0000, 80.0000" where LUNITS is 2 and LUPREC 4.
        /// </summary>
        private static IReadOnlyList<string> RowsOf(DxfDatabase database, DxfBlockReference insert)
        {
            DxfBlockPropertiesTable table = insert.DynamicBlockTableRecord.BlockPropertiesTable;

            if (table == null)
            {
                return Array.Empty<string>();
            }

            var rows = new List<string>();

            foreach (DxfBlockPropertiesTableRow row in table.Rows)
            {
                var cells = new List<string>();

                for (int i = 0; i < row.Values.Count; i++)
                {
                    cells.Add(
                        row.Values[i] is double number
                            ? table.Columns[i].Kind == DxfBlockPropertiesTableColumnKind.Angle
                                ? CadUnits.Turned(number, database.Aunits, database.Auprec)
                                : CadUnits.Length(number, database.Lunits, database.Luprec)
                            : Convert.ToString(row.Values[i], CultureInfo.InvariantCulture)
                    );
                }

                rows.Add(string.Join(", ", cells));
            }

            return rows;
        }

        /// <summary>
        /// Drags a custom grip of a dynamic INSERT to a point, as AutoCAD's: a linear grip sets the distance from the base point
        /// along its parameter, a rotation grip turns its angle by the turn about the base point from the grip to the point, a
        /// point grip sets its position, the end grip of a polar parameter its distance and angle from the base point (its base
        /// grip moves the base point), an XY grip its distances along
        /// x and y (<see cref="Plan"/>); worked in the block's own coordinates and taken to the value set by the library. A flip
        /// grip dragged flips the block, as a click does; a visibility, a lookup or a block table grip is refused. One undo step.
        /// </summary>
        internal static CadEditResult Drag(CadDocument document, string handle, CadGrip grip, GeoPoint2 to)
        {
            switch (grip.Kind)
            {
                case CadGripKind.CustomFlip:
                    return Click(document, handle, grip.Index);
                case CadGripKind.CustomList:
                    return CadEditResult.Refuse(CadTexts.Get("error.dynamic-blocks.click-the-grip-to-choose-from"));
            }

            Action<DxfBlockReference> write = Plan(
                (DxfBlockReference)document.FindEntity(handle),
                grip,
                to,
                out string refused
            );

            return write == null
                ? CadEditResult.Refuse(refused)
                : Apply(
                    document,
                    handle,
                    "Grip " + grip.Index, // not translated: the name of an edit, read by programs
                    CadCommands.Values(grip.Point.X, grip.Point.Y),
                    CadCommands.Values(to.X, to.Y),
                    write
                );
        }

        /// <summary>
        /// What a custom grip dragged to a point sets of an INSERT, as <see cref="Drag"/> says, the INSERT the grip was read of
        /// or a copy of it in its place: null, with the reason, where the point gives no value. A corner of an XY parameter
        /// sets the distance of the axis it takes from the end point and moves the base point along the other, as AutoCAD 2021
        /// did: the corner of base x and end y dragged by (20, 10) on a rectangle 100 by 50 sets a Height of 60 and moves the
        /// base point's x to 20, so that Width reads 80 and the right edge stays at x 100 (plugins GhDb1 and GhDy2a). The base
        /// grip of an XY, a linear or a polar parameter moves the base point, the end point staying
        /// (<see cref="DxfDynamicBlockReferenceProperty.MoveBasePoint"/>), the distances taken to the value set; the end grip of
        /// a linear, an XY or a polar parameter drags the end point (<see cref="DxfDynamicBlockReferenceProperty.MoveEndPoint"/>),
        /// which keeps the GRIPLOC AutoCAD wrote in the INSERT's history; so do the grip of a point parameter, the end grip of a
        /// rotation parameter and the corners of an XY parameter other than its end corner
        /// (<see cref="DxfDynamicBlockReferenceProperty.MoveCornerPoint"/>). Either grip of a linear parameter measured from
        /// its middle sets the distance, twice how far the point is from the middle along the parameter.
        /// </summary>
        internal static Action<DxfBlockReference> Plan(
            DxfBlockReference insert,
            CadGrip grip,
            GeoPoint2 to,
            out string refused
        )
        {
            DxfDynamicBlockGrip custom = grip.Custom;
            refused = null;

            if (
                grip.Kind == CadGripKind.CustomLinear
                && ConstraintOf(insert, custom) is DxfBlockConstraintParameter held
            )
            {
                return PlanConstraint(insert, custom, held, to, out refused);
            }

            if (grip.Kind == CadGripKind.CustomLinear && IsMeasuredFromMiddle(insert, custom))
            {
                return PlanFromMiddle(insert, custom, to, out refused);
            }

            if (grip.Kind == CadGripKind.CustomLinear)
            {
                // The base grip of a linear parameter moves its base point along the line, the end point staying.
                if (custom.Position.IsEqualTo(custom.BasePoint, Tolerance.Default))
                {
                    var by = new GeoVector3(to.X - custom.Position.X, to.Y - custom.Position.Y, 0.0);

                    if (!Guard.IsFinite(by.X) || !Guard.IsFinite(by.Y))
                    {
                        refused = CadTexts.Get("error.dynamic-blocks.the-grip-point-is-not-finite");
                        return null;
                    }

                    return i => MoveBase(i, custom.PropertyNames[0], by);
                }

                // The side of the base point the grip stands on: a flip that mirrored the parameter leaves the grip's direction
                // as the block has it.
                double side =
                    (custom.Position.X - custom.BasePoint.X) * custom.Direction.X
                        + (custom.Position.Y - custom.BasePoint.Y) * custom.Direction.Y
                    < 0.0
                        ? -1.0
                        : 1.0;
                double distance =
                    side
                    * (
                        (to.X - custom.BasePoint.X) * custom.Direction.X
                        + (to.Y - custom.BasePoint.Y) * custom.Direction.Y
                    );

                if (!(distance > Tolerance.Default.EqualPoint) || !Guard.IsFinite(distance))
                {
                    refused = CadTexts.Get("error.dynamic-blocks.the-distance-must-be-above-nought");
                    return null;
                }

                var end = new GeoPoint3(to.X, to.Y, custom.Position.Z);
                return i => MoveEnd(i, custom.PropertyNames[0], end);
            }

            // The rest are worked in the block's own coordinates: the INSERT may be turned, mirrored or scaled.
            if (!insert.BlockTransform.TryGetInverse(out GeoTransform3 inverse, Tolerance.Default))
            {
                refused = CadTexts.Get("error.dynamic-blocks.the-block-reference-cannot-be-worked");
                return null;
            }

            GeoVector3 factors = insert.ScaleFactors;
            double scale = Math.Max(Math.Abs(factors.X), Math.Max(Math.Abs(factors.Y), Math.Abs(factors.Z)));
            GeoPoint3 local = inverse.Transform(new GeoPoint3(to.X, to.Y, custom.Position.Z));
            GeoPoint3 origin = inverse.Transform(custom.BasePoint);

            switch (custom.GripType)
            {
                case DxfDynamicBlockGripType.Point:
                {
                    // The position goes to the point; the history keeps one GRIPLOC of the grip where the block keeps one.
                    var spot = new GeoPoint3(to.X, to.Y, custom.Position.Z);
                    return i => MoveEnd(i, custom.PropertyNames[0], spot);
                }

                case DxfDynamicBlockGripType.XY:
                {
                    // The end grip takes both distances from the point; a corner takes one from the end point and moves the base
                    // point along the other axis, as AutoCAD 2021 did: the corner of base x and end y dragged by (20, 10) on a plate
                    // 100 by 50 gave a Height of 60 and a Width of 80, the right edge staying at x 100 (plugin GhDy2a); the base grip
                    // moves it along both, the end point staying.
                    GeoPoint3 at = inverse.Transform(custom.Position);
                    bool setsX = !(Math.Abs(at.X - origin.X) <= Tolerance.Default.EqualPoint);
                    bool setsY = !(Math.Abs(at.Y - origin.Y) <= Tolerance.Default.EqualPoint);
                    double x = Math.Abs(local.X - origin.X) * scale,
                        y = Math.Abs(local.Y - origin.Y) * scale;

                    if (
                        (setsX && (!(x > Tolerance.Default.EqualPoint) || !Guard.IsFinite(x)))
                        || (setsY && (!(y > Tolerance.Default.EqualPoint) || !Guard.IsFinite(y)))
                    )
                    {
                        refused = CadTexts.Get("error.dynamic-blocks.the-distances-must-be-above-nought");
                        return null;
                    }

                    GeoVector3 moves = insert.BlockTransform.Transform(
                        new GeoVector3(setsX ? 0.0 : local.X - at.X, setsY ? 0.0 : local.Y - at.Y, 0.0)
                    );

                    if (!Guard.IsFinite(moves.X) || !Guard.IsFinite(moves.Y) || !Guard.IsFinite(moves.Z))
                    {
                        refused = CadTexts.Get("error.dynamic-blocks.the-grip-point-is-not-finite");
                        return null;
                    }

                    // The end grip takes both distances from the end point dragged, as AutoCAD's does: one GRIPLOC of the grip in
                    // the INSERT's history where the block keeps one (plugin GhDb4a).
                    if (setsX && setsY)
                    {
                        var end = new GeoPoint3(to.X, to.Y, custom.Position.Z);
                        return i => MoveEnd(i, custom.PropertyNames[0], end);
                    }

                    // A corner takes one distance and moves the base point along the other axis in one drag, which keeps one GRIPLOC
                    // of the corner's grip where the block keeps a history; the base grip moves the base point alone.
                    if (setsX || setsY)
                    {
                        var corner = new GeoPoint3(to.X, to.Y, custom.Position.Z);
                        return i => MoveCorner(i, custom.PropertyNames[0], corner, setsX);
                    }

                    return i => MoveBase(i, custom.PropertyNames[0], moves);
                }

                case DxfDynamicBlockGripType.Polar:
                {
                    // The base grip moves the base point, the end point staying, as AutoCAD 2021 did with the pointer's second
                    // grip (plugin GhDy3a); the end grip takes the distance and the angle from the base point.
                    if (custom.Position.IsEqualTo(custom.BasePoint, Tolerance.Default))
                    {
                        var by = new GeoVector3(to.X - custom.Position.X, to.Y - custom.Position.Y, 0.0);

                        if (!Guard.IsFinite(by.X) || !Guard.IsFinite(by.Y))
                        {
                            refused = CadTexts.Get("error.dynamic-blocks.the-grip-point-is-not-finite");
                            return null;
                        }

                        return i => MoveBase(i, custom.PropertyNames[0], by);
                    }

                    double dx = local.X - origin.X,
                        dy = local.Y - origin.Y;
                    double distance = Math.Sqrt(dx * dx + dy * dy) * scale;

                    if (!(distance > Tolerance.Default.EqualPoint) || !Guard.IsFinite(distance))
                    {
                        refused = CadTexts.Get("error.dynamic-blocks.the-distance-must-be-above-nought");
                        return null;
                    }

                    var end = new GeoPoint3(to.X, to.Y, custom.Position.Z);
                    return i => MoveEnd(i, custom.PropertyNames[0], end);
                }

                case DxfDynamicBlockGripType.Rotation:
                {
                    // A rotation: the angle of the point about the base point, from the base angle; the history keeps one GRIPLOC of
                    // the end grip where the block keeps one.
                    double dist = local.DistanceTo(origin);

                    if (!(dist > Tolerance.Default.EqualPoint) || !Guard.IsFinite(dist))
                    {
                        refused = CadTexts.Get("error.dynamic-blocks.the-point-must-be-off-the");
                        return null;
                    }

                    var turn = new GeoPoint3(to.X, to.Y, custom.Position.Z);
                    return i => MoveEnd(i, custom.PropertyNames[0], turn);
                }

                default:
                    refused = CadTexts.Get("error.dynamic-blocks.the-grip-is-not-dragged");
                    return null;
            }
        }

        // What IsMeasuredFromMiddle found for a grip: a drag asks it at every move of the pointer, and reading the block's
        // parameters takes some tens of microseconds. A grip is read anew after an edit, and asked anew with it.
        private static readonly ConditionalWeakTable<DxfDynamicBlockGrip, object> FromMiddle =
            new ConditionalWeakTable<DxfDynamicBlockGrip, object>();

        private static bool IsMeasuredFromMiddle(DxfBlockReference insert, DxfDynamicBlockGrip grip) =>
            (bool)FromMiddle.GetValue(grip, g => ReadsFromMiddle(insert, g));

        // Whether a linear grip is of a parameter measured from its middle (Base location Midpoint), by its property's label.
        private static bool ReadsFromMiddle(DxfBlockReference insert, DxfDynamicBlockGrip grip)
        {
            try
            {
                DxfBlockTableRecord block = insert.DynamicBlockTableRecord;
                DxfBlockElement parameter =
                    block == null
                        ? null
                        : DxfBlockAuthoring
                            .Elements(block)
                            .Find(e =>
                                e.Kind == DxfBlockElementKind.Linear
                                && e.Labels.Count > 0
                                && e.Labels[0] == grip.PropertyNames[0]
                            );
                return parameter != null && DxfBlockAuthoring.BaseLocationIsMidpoint(parameter);
            }
            catch (NotSupportedException)
            {
                return false;
            }
        }

        // A grip of a linear parameter measured from its middle drags both ends at once, as AutoCAD 2021 does: the end grip
        // of a distance of 100 dragged 20 on sets 140, the start 20 back and the end 20 on. The library moves no end point of
        // such a parameter, so the distance is set, which it takes to the value set.
        private static Action<DxfBlockReference> PlanFromMiddle(
            DxfBlockReference insert,
            DxfDynamicBlockGrip grip,
            GeoPoint2 to,
            out string refused
        )
        {
            refused = null;
            string name = grip.PropertyNames[0];
            DxfDynamicBlockReferenceProperty shown = PropertiesOf(insert).FirstOrDefault(p => p.PropertyName == name);

            if (shown == null)
            {
                refused = CadTexts.Get("error.dynamic-blocks.the-grip-is-not-dragged");
                return null;
            }

            double distance = Convert.ToDouble(shown.Value, CultureInfo.InvariantCulture);

            // The way out of the middle through this grip. The end grip stands off the base point, along its direction or,
            // where a flip mirrored the parameter, against it; the start grip stands at the base point and points outwards.
            bool start = grip.Position.IsEqualTo(grip.BasePoint, Tolerance.Default);
            double side =
                !start
                && (grip.Position.X - grip.BasePoint.X) * grip.Direction.X
                    + (grip.Position.Y - grip.BasePoint.Y) * grip.Direction.Y
                    < 0.0
                    ? -1.0
                    : 1.0;
            double x = side * grip.Direction.X,
                y = side * grip.Direction.Y;
            double half = (start ? -0.5 : 0.5) * distance;
            double value = 2.0 * ((to.X - grip.BasePoint.X - half * x) * x + (to.Y - grip.BasePoint.Y - half * y) * y);

            if (!(value > Tolerance.Default.EqualPoint) || !Guard.IsFinite(value))
            {
                refused = CadTexts.Get("error.dynamic-blocks.the-distance-must-be-above-nought");
                return null;
            }

            return i => Set(i, name, value);
        }

        // The constraint parameter a grip is of, by its property; null of another parameter's grip.
        private static DxfBlockConstraintParameter ConstraintOf(DxfBlockReference insert, DxfDynamicBlockGrip grip)
        {
            try
            {
                return insert.DynamicBlockTableRecord?.ConstraintParameters.FirstOrDefault(p =>
                    p.Name == grip.PropertyNames[0]
                );
            }
            catch (NotSupportedException)
            {
                return null;
            }
        }

        // A constraint parameter's grip sets the value the point gives, which the block's constraints solve: a distance along
        // the grip's direction, of an angle the sweep from its other arm. The library moves no end point of it.
        private static Action<DxfBlockReference> PlanConstraint(
            DxfBlockReference insert,
            DxfDynamicBlockGrip grip,
            DxfBlockConstraintParameter parameter,
            GeoPoint2 to,
            out string refused
        )
        {
            refused = null;
            double value;

            if (parameter.Type == DxfConstraintParameterType.Angular)
            {
                if (!insert.BlockTransform.TryGetInverse(out GeoTransform3 inverse, Tolerance.Default))
                {
                    refused = CadTexts.Get("error.dynamic-blocks.the-block-reference-cannot-be-worked");
                    return null;
                }

                // The turn from where the grip stands, added to the value it has.
                GeoPoint3 vertex = parameter.Vertex ?? parameter.BasePoint;
                GeoPoint3 now = inverse.Transform(grip.Position);
                GeoPoint3 then = inverse.Transform(new GeoPoint3(to.X, to.Y, grip.Position.Z));
                double turn =
                    Math.Atan2(then.Y - vertex.Y, then.X - vertex.X) - Math.Atan2(now.Y - vertex.Y, now.X - vertex.X);
                value = Convert.ToDouble(
                    PropertiesOf(insert).First(p => p.PropertyName == grip.PropertyNames[0]).Value,
                    CultureInfo.InvariantCulture
                );
                value = (value + turn) % (2.0 * Math.PI);
                value = value < 0.0 ? value + 2.0 * Math.PI : value;
            }
            else
            {
                value = Math.Abs(
                    (to.X - grip.BasePoint.X) * grip.Direction.X + (to.Y - grip.BasePoint.Y) * grip.Direction.Y
                );
            }

            if (!(value > Tolerance.Default.EqualPoint) || !Guard.IsFinite(value))
            {
                refused = CadTexts.Get("error.dynamic-blocks.the-distance-must-be-above-nought");
                return null;
            }

            string name = grip.PropertyNames[0];
            return i =>
            {
                DxfDynamicBlockReferenceProperty property = Find(i, name)
                    ?? throw new InvalidOperationException(
                        CadTexts.Format("cmd.dynamic-blocks.the-block-reference-has-no-property", i.Handle, name)
                    );
                SetValue(property, value);
            };
        }

        /// <summary>The custom grips of an INSERT, as <see cref="DxfBlockReference.GetDynamicGrips"/> gives them; none where they cannot be read.</summary>
        internal static IReadOnlyList<DxfDynamicBlockGrip> GripsOf(DxfBlockReference insert)
        {
            try
            {
                return WithoutPolarFromMiddle(insert, insert.GetDynamicGrips());
            }
            catch (Exception exception)
                when (exception is NotSupportedException
                    || exception is InvalidOperationException
                    || exception is ArgumentException
                    || exception is FormatException
                )
            {
                GeometryHelperLog.Debug(
                    "CadDynamicBlocks: the grips of the dynamic block reference "
                        + insert.Handle
                        + " are not shown: "
                        + exception.Message
                );
                return Array.Empty<DxfDynamicBlockGrip>();
            }
        }

        // The grips of a polar parameter measured from its middle are not ones the library moves, so none is offered.
        private static IReadOnlyList<DxfDynamicBlockGrip> WithoutPolarFromMiddle(
            DxfBlockReference insert,
            IReadOnlyList<DxfDynamicBlockGrip> grips
        )
        {
            if (!grips.Any(g => g.GripType == DxfDynamicBlockGripType.Polar))
            {
                return grips;
            }

            var held = new HashSet<string>(
                DxfBlockAuthoring
                    .Elements(insert.DynamicBlockTableRecord)
                    .Where(e => e.Parameter is DxfBlockPolarParameter && DxfBlockAuthoring.BaseLocationIsMidpoint(e))
                    .Select(e => ((DxfBlockPolarParameter)e.Parameter).DistanceName),
                StringComparer.Ordinal
            );

            return held.Count == 0
                ? grips
                : grips
                    .Where(g => g.GripType != DxfDynamicBlockGripType.Polar || !held.Contains(g.PropertyNames[0]))
                    .ToArray();
        }

        /// <summary>The kind of grip a custom grip is drawn and worked as.</summary>
        internal static CadGripKind KindOf(DxfDynamicBlockGrip grip)
        {
            switch (grip.GripType)
            {
                case DxfDynamicBlockGripType.Linear:
                    return CadGripKind.CustomLinear;
                case DxfDynamicBlockGripType.Rotation:
                    return CadGripKind.CustomRotation;
                case DxfDynamicBlockGripType.Flip:
                    return CadGripKind.CustomFlip;
                case DxfDynamicBlockGripType.Visibility:
                case DxfDynamicBlockGripType.Lookup:
                case DxfDynamicBlockGripType.BlockTable:
                    return CadGripKind.CustomList;
                default:
                    return CadGripKind.CustomPoint;
            }
        }

        /// <summary>
        /// The name a block reference is shown by, as AutoCAD's <c>EffectiveName</c>: its dynamic block's, whatever the INSERT's
        /// scale (<c>DOOR_900</c> for the <c>*U3</c> it places, also scaled 2 by 3), else its own.
        /// </summary>
        internal static string NameOf(DxfBlockReference insert)
        {
            // Only the anonymous copy of a dynamic block (*U1) stands for another block; reading what it stands for takes the
            // extended data of its record, which a drawing of 100 000 block references of plain blocks need not pay for.
            string own = insert.Name;

            if (own == null || !own.StartsWith("*U", StringComparison.OrdinalIgnoreCase))
            {
                return own;
            }

            try
            {
                return insert.DynamicBlockTableRecord?.Name ?? own;
            }
            catch (Exception exception)
                when (exception is NotSupportedException || exception is InvalidOperationException)
            {
                return insert.Name;
            }
        }

        // Whether the block an INSERT places is dynamic, which IsDynamicBlock of the INSERT does not say of one scaled unlike
        // along its axes; AutoCAD 2021's RESETBLOCK puts such a one back too.
        private static bool IsOfDynamicBlock(DxfBlockReference insert)
        {
            try
            {
                return insert.DynamicBlockTableRecord?.IsDynamicBlock == true;
            }
            catch (Exception exception)
                when (exception is NotSupportedException
                    || exception is InvalidOperationException
                    || exception is FormatException
                )
            {
                return false;
            }
        }

        /// <summary>Whether an INSERT places a dynamic block; false where that cannot be read.</summary>
        internal static bool IsDynamic(DxfBlockReference insert)
        {
            try
            {
                return insert.IsDynamicBlock;
            }
            catch (Exception exception)
                when (exception is NotSupportedException
                    || exception is InvalidOperationException
                    || exception is FormatException
                )
            {
                return false;
            }
        }

        /// <summary>
        /// <see cref="SetProperty"/> of a value typed into Properties, an angle read as Properties shows it: in the drawing's
        /// units (AUNITS) or with the mark of its own (100g, 45d30', 1.57r), from ANGBASE and clockwise with ANGDIR 1. 100 typed
        /// where AUNITS is 2 is 100 grads. <see cref="SetProperty"/> itself takes an angle in degrees from the X axis.
        /// </summary>
        internal static CadEditResult SetTypedProperty(
            CadDocument document,
            IReadOnlyCollection<string> handles,
            string name,
            string typed
        )
        {
            DxfDatabase database = document.Database;

            if (
                handles.Any(h =>
                    document.FindEntity(h) is DxfBlockReference insert
                    && FindVisible(insert, name)?.UnitsType == DxfDynamicBlockReferencePropertyUnitsType.Angular
                ) && CadUnits.TryAngle(typed, database.Aunits, out double radians)
            )
            {
                double direction = CadUnits.ToDirection(radians, database.Angbase, database.Angdir);
                typed = (direction * 180.0 / Math.PI).ToString("R", CultureInfo.InvariantCulture);
            }

            return SetProperty(document, handles, name, typed);
        }

        /// <summary>One edit of one INSERT, its record a reshape of the grip or the property named.</summary>
        private static CadEditResult Apply(
            CadDocument document,
            string handle,
            string property,
            string was,
            string went,
            Action<DxfBlockReference> write
        )
        {
            if (CadLayerEditor.IsLocked(document.Database, document.FindEntity(handle).Layer))
            {
                return CadEditResult.Refuse(CadTexts.Get("cmd.common.on-locked-layer"));
            }

            var record = new CadEditRecord(CadEditRecordKind.Reshaped, handle, property, was, went);
            return document.ApplyEdit("GRIP", new[] { record }, s =>
                write((DxfBlockReference)s.Document.FindEntity(handle))
            );
        }

        /// <summary>The custom grip of an index of an INSERT; null, with the reason, where it has none.</summary>
        private static CadGrip GripOf(CadDocument document, string handle, int gripIndex, out string refused)
        {
            DxfEntity entity = handle == null ? null : document.FindEntity(handle);
            refused = null;

            if (!(entity is DxfBlockReference))
            {
                refused = CadTexts.Format("error.dynamic-blocks.the-drawing-has-no-block-reference", handle);
                return null;
            }

            IReadOnlyList<CadGrip> grips = CadGrips.Of(entity);

            if (gripIndex < 0 || gripIndex >= grips.Count || grips[gripIndex].Custom == null)
            {
                refused = CadTexts.Format("error.dynamic-blocks.the-block-reference-has-no-custom", gripIndex);
                return null;
            }

            return grips[gripIndex];
        }

        /// <summary>The properties of an INSERT of a dynamic block; none where it places none or they cannot be read.</summary>
        internal static IReadOnlyList<DxfDynamicBlockReferenceProperty> PropertiesOf(DxfBlockReference insert)
        {
            try
            {
                return IsDynamic(insert)
                    ? insert.DynamicBlockReferencePropertyCollection
                    : Array.Empty<DxfDynamicBlockReferenceProperty>();
            }
            catch (Exception exception)
                when (exception is NotSupportedException
                    || exception is InvalidOperationException
                    || exception is FormatException
                )
            {
                return Array.Empty<DxfDynamicBlockReferenceProperty>();
            }
        }

        /// <summary>
        /// The visible property of a name of an INSERT, the first shown in the current visibility state; null for none. A
        /// property may be named "Width " with a space at its end, which nobody sees: where none has the name as it is given,
        /// the first that differs from it only in the spaces at its ends is the one meant.
        /// </summary>
        private static DxfDynamicBlockReferenceProperty FindVisible(DxfBlockReference insert, string name)
        {
            List<DxfDynamicBlockReferenceProperty> visible = PropertiesOf(insert)
                .Where(p => p.Show && p.VisibleInCurrentVisibilityState)
                .ToList();
            return visible.Find(p => p.PropertyName == name)
                ?? visible.Find(p => p.PropertyName?.Trim() == name?.Trim());
        }

        /// <summary>The property of a name of an INSERT, the first of it; null for none.</summary>
        private static DxfDynamicBlockReferenceProperty Find(DxfBlockReference insert, string name)
        {
            foreach (DxfDynamicBlockReferenceProperty property in PropertiesOf(insert))
            {
                if (property.PropertyName == name)
                {
                    return property;
                }
            }

            return null;
        }

        /// <summary>Sets a property of a name of an INSERT, read anew, as the library works the block out.</summary>
        private static void Set(DxfBlockReference insert, string name, object value, bool visibleOnly = false)
        {
            DxfDynamicBlockReferenceProperty property = (visibleOnly ? FindVisible(insert, name) : Find(insert, name))
                ?? throw new InvalidOperationException(
                    CadTexts.Format("cmd.dynamic-blocks.the-block-reference-has-no-property", insert.Handle, name)
                );
            SetValue(property, value);
        }

        // A value the library refuses is refused in its words, without the tail .NET puts to them.
        private static void SetValue(DxfDynamicBlockReferenceProperty property, object value)
        {
            try
            {
                property.Value = value;
            }
            catch (ArgumentException exception)
            {
                throw new InvalidOperationException(CadBlockAuthoring.Readable(exception), exception);
            }
        }

        /// <summary>Moves the base point of the parameter a property of a name of an INSERT is of, read anew, as the library works the block out.</summary>
        private static void MoveBase(DxfBlockReference insert, string name, GeoVector3 by)
        {
            DxfDynamicBlockReferenceProperty property = Find(insert, name)
                ?? throw new InvalidOperationException(
                    CadTexts.Format("cmd.dynamic-blocks.the-block-reference-has-no-property", insert.Handle, name)
                );
            property.MoveBasePoint(by);
        }

        /// <summary>Drags the end grip of the linear, XY or polar parameter a property of a name of an INSERT is of to a point, read anew, as the library works the block out.</summary>
        private static void MoveEnd(DxfBlockReference insert, string name, GeoPoint3 to)
        {
            DxfDynamicBlockReferenceProperty property = Find(insert, name)
                ?? throw new InvalidOperationException(
                    CadTexts.Format("cmd.dynamic-blocks.the-block-reference-has-no-property", insert.Handle, name)
                );
            property.MoveEndPoint(to);
        }

        /// <summary>Drags a corner grip of the XY parameter a property of a name of an INSERT is of to a point, read anew, as the library works the block out.</summary>
        private static void MoveCorner(DxfBlockReference insert, string name, GeoPoint3 to, bool takesXFromEnd)
        {
            DxfDynamicBlockReferenceProperty property = Find(insert, name)
                ?? throw new InvalidOperationException(
                    CadTexts.Format("cmd.dynamic-blocks.the-block-reference-has-no-property", insert.Handle, name)
                );
            property.MoveCornerPoint(to, takesXFromEnd);
        }

        /// <summary>The value of a property as the palette writes it.</summary>
        private static string TextOf(DxfDynamicBlockReferenceProperty property, Func<double, string> angle)
        {
            switch (property.Value)
            {
                case null:
                    return string.Empty;
                case double number when property.UnitsType == DxfDynamicBlockReferencePropertyUnitsType.Angular:
                    return angle(number);
                case double number:
                    return (Math.Abs(number) < 5E-5 ? 0.0 : number).ToString("0.0000", CultureInfo.InvariantCulture);
                case short state when property.StateNames.Count == 2 && (state == 0 || state == 1):
                    return property.StateNames[state];
                case IFormattable formattable:
                    return formattable.ToString(null, CultureInfo.InvariantCulture);
                default:
                    return property.Value.ToString();
            }
        }

        /// <summary>The drop-down of a property: a flip's state names, else the texts allowed (of a visibility or a lookup); null for a value typed.</summary>
        private static IReadOnlyList<string> ChoicesOf(DxfDynamicBlockReferenceProperty property)
        {
            if (property.Value is short && property.StateNames.Count == 2)
            {
                return property.StateNames;
            }

            if (!(property.Value is string))
            {
                return null;
            }

            var choices = new List<string>();

            foreach (object allowed in property.GetAllowedValues())
            {
                if (allowed is string text && !choices.Contains(text))
                {
                    choices.Add(text);
                }
            }

            return choices.Count > 0 ? choices : null;
        }

        /// <summary>The value of a text typed for a property; null and the value, or the reason it is not one.</summary>
        private static string Parse(DxfDynamicBlockReferenceProperty property, string text, out object value)
        {
            value = null;

            switch (property.Value)
            {
                case double _:
                    if (
                        !double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double number)
                        || double.IsNaN(number)
                        || double.IsInfinity(number)
                    )
                    {
                        return CadTexts.Format("cmd.dynamic-blocks.the-value-of-must-be-a-2", property.PropertyName);
                    }

                    double scaled =
                        property.UnitsType == DxfDynamicBlockReferencePropertyUnitsType.Angular
                            ? number * (Math.PI / 180.0)
                            : number;

                    if (!Guard.IsFinite(scaled))
                    {
                        return CadTexts.Format("cmd.dynamic-blocks.the-value-of-must-be-a-2", property.PropertyName);
                    }

                    value = scaled;
                    return null;
                case short _:
                    for (int i = 0; i < property.StateNames.Count; i++)
                    {
                        if (string.Equals(property.StateNames[i], text, StringComparison.OrdinalIgnoreCase))
                        {
                            value = (short)i;
                            return null;
                        }
                    }

                    if (!short.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out short whole))
                    {
                        return property.StateNames.Count == 2
                            ? CadTexts.Format(
                                "cmd.dynamic-blocks.the-value-of-must-be-or",
                                property.PropertyName,
                                property.StateNames[0],
                                property.StateNames[1]
                            )
                            : CadTexts.Format("cmd.dynamic-blocks.the-value-of-must-be-a-whole", property.PropertyName);
                    }

                    value = whole;
                    return null;
                default:
                    value = text;
                    return null;
            }
        }

        /// <summary>An angle in radians written in degrees to 4 places, for a record's old value.</summary>
        private static string Degrees(double radians) =>
            (radians * 180.0 / Math.PI).ToString("0.####", CultureInfo.InvariantCulture);
    }
}
